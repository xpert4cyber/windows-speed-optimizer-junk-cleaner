using System.Text.Json;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Enterprise Windows Logs Manager:
/// - Enumerates EVERY Windows Event Log (Get-WinEvent -ListLog *): Enabled/Disabled, Type, Size, MaxSize, Records, Mode
/// - Safely toggles any Event Log Enabled/Disabled via wevtutil.exe sl (guards core logs with warning)
/// - Safely clears non-Security logs via wevtutil.exe cl
/// - Scans OS and third-party .log / .etl / .dmp files across Windows\Logs, Panther, CBS, DISM, WER, ProgramData & AppData
/// </summary>
public sealed class WindowsLogsService
{
    private readonly WsocLogger _logger;

    private static readonly HashSet<string> CriticalCoreLogs = new(StringComparer.OrdinalIgnoreCase)
    {
        "Security", "System", "Application", "Setup",
        "Microsoft-Windows-Windows Defender/Operational",
        "Microsoft-Windows-PowerShell/Operational",
        "Microsoft-Windows-Sysmon/Operational"
    };

    public WindowsLogsService(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<LogsScanSummary> ScanAllLogsAsync(CancellationToken ct = default)
    {
        _logger.Section("LOGS", "Scanning All Windows Event Logs & Third-Party Disk Logs");
        var eventTask = EnumerateEventLogsAsync(ct);
        var diskTask = Task.Run(() => ScanDiskLogFiles(ct), ct);

        await Task.WhenAll(eventTask, diskTask).ConfigureAwait(false);

        var evLogs = eventTask.Result;
        var diskLogs = diskTask.Result;

        var summary = new LogsScanSummary(
            EventLogs: evLogs,
            ThirdPartyLogFiles: diskLogs,
            TotalEventLogs: evLogs.Count,
            EnabledEventLogs: evLogs.Count(l => l.IsEnabled),
            DisabledEventLogs: evLogs.Count(l => !l.IsEnabled),
            TotalEventLogMb: Math.Round(evLogs.Sum(l => l.SizeMb), 2),
            OversizedEventLogCount: evLogs.Count(l => l.SizeMb >= 10.0),
            TotalDiskLogFilesMb: Math.Round(diskLogs.Sum(f => f.SizeMb), 2),
            ScannedAt: DateTime.Now);

        _logger.Ok("LOGS", $"Found {summary.TotalEventLogs} Windows Event Logs ({summary.EnabledEventLogs} enabled, {summary.DisabledEventLogs} disabled, {summary.TotalEventLogMb:N1} MB) + {diskLogs.Count} disk log files ({summary.TotalDiskLogFilesMb:N1} MB).");
        return summary;
    }

    public async Task<(bool Succeeded, string Message)> SetEventLogEnabledAsync(string logName, bool enable, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(logName)) return (false, "Invalid log name.");
        var res = await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("wevtutil.exe"),
            ["sl", logName, $"/e:{(enable ? "true" : "false")}"],
            15_000, ct: ct).ConfigureAwait(false);

        var ok = res.ExitCode == 0;
        var detail = res.ExitCode == 87
            ? "classic/immutable Windows Event Log cannot be enabled/disabled via wevtutil — only cleared"
            : res.ExitCode == 5
                ? "Administrator rights required"
                : $"exit {res.ExitCode}";
        var msg = ok
            ? $"{(enable ? "Enabled" : "Disabled")} Windows Event Log: {logName}"
            : $"Could not modify '{logName}' ({detail}).";
        _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, "LOGS", msg);
        return (ok, msg);
    }

    public async Task<(bool Succeeded, string Message)> ClearEventLogAsync(string logName, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(logName)) return (false, "Invalid log name.");
        var res = await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("wevtutil.exe"),
            ["cl", logName],
            20_000, ct: ct).ConfigureAwait(false);

        var ok = res.ExitCode == 0;
        var msg = ok
            ? $"Cleared Windows Event Log: {logName}"
            : $"Could not clear '{logName}' (exit {res.ExitCode}; Administrator rights required).";
        _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, "LOGS", msg);
        return (ok, msg);
    }

    public static IReadOnlySet<string> CriticalCoreLogNames => CriticalCoreLogs;

    public static bool IsCriticalCoreLog(string logName) =>
        !string.IsNullOrWhiteSpace(logName) && CriticalCoreLogs.Contains(logName);

    public static int EstimateOperationSeconds(int channelCount, bool isClear) =>
        Math.Max(2, (int)Math.Ceiling(channelCount * (isClear ? 0.14 : 0.10)));

    public static bool IsDiskLogOlderThanSafetyWindow(DateTime lastModified, double minAgeHours = 1.0) =>
        lastModified <= DateTime.Now.AddHours(-minAgeHours);

    public string? GetLatestEnabledLogsBackupPath()
    {
        try
        {
            if (!Directory.Exists(_logger.BackupsDir)) return null;
            return Directory.GetFiles(_logger.BackupsDir, "event_logs_state_*.json")
                .OrderByDescending(Path.GetFileName)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    public async Task<string?> BackupEnabledLogStatesAsync(
        IReadOnlyList<WindowsEventLogInfo> logs,
        string reason,
        CancellationToken ct = default)
    {
        try
        {
            Directory.CreateDirectory(_logger.BackupsDir);
            var enabledNames = logs
                .Where(l => l.IsEnabled && !IsCriticalCoreLog(l.LogName))
                .Select(l => l.LogName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n)
                .ToList();

            var snap = new EnabledLogsBackupSnapshot(DateTime.Now.ToString("o"), reason, enabledNames);
            var filePath = Path.Combine(_logger.BackupsDir, $"event_logs_state_{DateTime.Now:yyyyMMdd_HHmmss}.json");
            var json = JsonSerializer.Serialize(snap, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(filePath, json, ct).ConfigureAwait(false);
            _logger.Ok("LOGS", $"Saved enabled-state backup ({enabledNames.Count} channel(s)) -> {filePath}");
            return filePath;
        }
        catch (Exception ex)
        {
            _logger.Warn("LOGS", $"Could not save enabled-state backup: {ex.Message}");
            return null;
        }
    }

    public async Task<BulkLogOperationResult> CleanAllLogsAsync(
        IReadOnlyList<WindowsEventLogInfo> targetLogs,
        bool includeOnlyPopulated = true,
        bool includeProtectedNonSecurity = false,
        bool dryRun = false,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var details = new List<string>();
        int ok = 0, skippedProt = 0, skippedEmpty = 0, failed = 0;
        double freedMb = 0;
        var list = targetLogs.DistinctBy(l => l.LogName, StringComparer.OrdinalIgnoreCase).ToList();
        var total = list.Count;

        _logger.Section("LOGS", dryRun ? $"Dry-Run Preview: Clean {total} Windows Event Log(s)" : $"Cleaning {total} Windows Event Log(s) Safely");

        for (var i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            var log = list[i];
            var pct = total > 0 ? Math.Clamp((int)Math.Round(((i + 1) / (double)total) * 100), 1, 99) : 100;
            progress?.Report(new TaskProgressReport(pct, $"[{i + 1}/{total}] Checking {log.LogName}..."));

            // Never clear Security silently; protect core OS/forensic logs unless explicitly requested (Security is ALWAYS protected in bulk!)
            if (log.LogName.Equals("Security", StringComparison.OrdinalIgnoreCase) ||
                (!includeProtectedNonSecurity && IsCriticalCoreLog(log.LogName)))
            {
                skippedProt++;
                details.Add($"[PROTECTED] Skipped core audit log: {log.LogName}");
                continue;
            }

            if (includeOnlyPopulated && log.RecordCount == 0 && log.SizeMb < 0.07)
            {
                skippedEmpty++;
                continue;
            }

            if (dryRun)
            {
                ok++;
                freedMb += log.SizeMb;
                continue;
            }

            var res = await ProcessRunner.RunAsync(
                ProcessRunner.System32Tool("wevtutil.exe"),
                ["cl", log.LogName],
                12_000, ct: ct).ConfigureAwait(false);

            if (res.ExitCode == 0)
            {
                ok++;
                freedMb += log.SizeMb;
            }
            else
            {
                failed++;
                if (details.Count < 40)
                    details.Add($"[SKIP] {log.LogName} (exit {res.ExitCode})");
            }
        }

        freedMb = Math.Round(freedMb, 2);
        var summary = dryRun
            ? $"Dry-Run: Would clear {ok} log channel(s) (~{freedMb:N2} MB). Protected & skipped: {skippedProt}. Already empty: {skippedEmpty}."
            : $"Cleared {ok} log channel(s) (~{freedMb:N2} MB freed). Protected & skipped: {skippedProt}. Already empty: {skippedEmpty}. Failed/Restricted: {failed}.";
        _logger.Log(dryRun ? LogLevel.DryRun : (failed > 0 && ok == 0 ? LogLevel.Warn : LogLevel.Ok), "LOGS", summary);
        progress?.Report(new TaskProgressReport(100, summary));
        return new BulkLogOperationResult(total, ok, skippedProt, skippedEmpty, failed, freedMb, dryRun, null, summary, details);
    }

    public async Task<BulkLogOperationResult> SetBatchEventLogsEnabledAsync(
        IReadOnlyList<WindowsEventLogInfo> targetLogs,
        bool enable,
        bool skipCriticalWhenDisabling = true,
        bool saveBackupBeforeDisable = true,
        bool dryRun = false,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var details = new List<string>();
        int ok = 0, skippedProt = 0, skippedClassic = 0, skippedSame = 0, failed = 0;
        var list = targetLogs.DistinctBy(l => l.LogName, StringComparer.OrdinalIgnoreCase).ToList();
        var total = list.Count;
        string? backupPath = null;

        if (!enable && !dryRun && saveBackupBeforeDisable && list.Any(l => l.IsEnabled && !IsCriticalCoreLog(l.LogName) && !l.IsClassicLog))
        {
            progress?.Report(new TaskProgressReport(2, "Saving enabled-state backup snapshot for rollback..."));
            backupPath = await BackupEnabledLogStatesAsync(list, "Before bulk disable event logs", ct).ConfigureAwait(false);
        }

        var verb = enable ? "Enabling" : "Disabling";
        _logger.Section("LOGS", dryRun ? $"Dry-Run Preview: {(enable ? "Enable" : "Disable")} {total} Event Log(s)" : $"{verb} {total} Event Log(s)");

        for (var i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            var log = list[i];
            var pct = total > 0 ? Math.Clamp((int)Math.Round(((i + 1) / (double)total) * 100), 1, 99) : 100;
            progress?.Report(new TaskProgressReport(pct, $"[{i + 1}/{total}] {verb} {log.LogName}..."));

            if (!enable && skipCriticalWhenDisabling && IsCriticalCoreLog(log.LogName))
            {
                skippedProt++;
                details.Add($"[PROTECTED] Kept critical log enabled: {log.LogName}");
                continue;
            }

            if (log.IsClassicLog && !enable)
            {
                skippedClassic++;
                if (details.Count < 40)
                    details.Add($"[CLASSIC] Windows classic log cannot be disabled (clear-only): {log.LogName}");
                continue;
            }

            if (log.IsEnabled == enable)
            {
                skippedSame++;
                continue;
            }

            if (dryRun)
            {
                ok++;
                continue;
            }

            var res = await ProcessRunner.RunAsync(
                ProcessRunner.System32Tool("wevtutil.exe"),
                ["sl", log.LogName, $"/e:{(enable ? "true" : "false")}"],
                10_000, ct: ct).ConfigureAwait(false);

            if (res.ExitCode == 0)
            {
                ok++;
            }
            else if (res.ExitCode == 87)
            {
                skippedClassic++;
                if (details.Count < 40)
                    details.Add($"[CLASSIC] {log.LogName} (immutable/clear-only, exit 87)");
            }
            else
            {
                failed++;
                if (details.Count < 40)
                    details.Add($"[SKIP] {log.LogName} (exit {res.ExitCode})");
            }
        }

        var actWord = enable ? "enable" : "disable";
        var pastWord = enable ? "Enabled" : "Disabled";
        var classicNote = skippedClassic > 0 ? $" Classic (clear-only): {skippedClassic}." : "";
        var summary = dryRun
            ? $"Dry-Run: Would {actWord} {ok} log channel(s). Protected & kept on: {skippedProt}.{classicNote} Already {(enable ? "enabled" : "disabled")}: {skippedSame}."
            : $"{pastWord} {ok} log channel(s). Protected & kept on: {skippedProt}.{classicNote} Already {(enable ? "enabled" : "disabled")}: {skippedSame}. Restricted/Failed: {failed}."
              + (backupPath is not null ? " Rollback snapshot saved." : "");
        _logger.Log(dryRun ? LogLevel.DryRun : (failed > 0 && ok == 0 ? LogLevel.Warn : LogLevel.Ok), "LOGS", summary);
        progress?.Report(new TaskProgressReport(100, summary));
        return new BulkLogOperationResult(total, ok, skippedProt, skippedSame, failed, 0, dryRun, backupPath, summary, details, skippedClassic);
    }

    public async Task<BulkLogOperationResult> RestoreEnabledLogStatesAsync(
        string? backupPath,
        bool dryRun,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var path = string.IsNullOrWhiteSpace(backupPath) ? GetLatestEnabledLogsBackupPath() : backupPath;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return new BulkLogOperationResult(0, 0, 0, 0, 1, 0, dryRun, null, "No saved enabled-logs backup snapshot found yet.", []);

        EnabledLogsBackupSnapshot? snap;
        try
        {
            var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
            snap = JsonSerializer.Deserialize<EnabledLogsBackupSnapshot>(json);
        }
        catch (Exception ex)
        {
            return new BulkLogOperationResult(0, 0, 0, 0, 1, 0, dryRun, path, $"Failed reading backup snapshot: {ex.Message}", []);
        }

        var names = snap?.EnabledLogNames ?? [];
        var list = names.Select(n => new WindowsEventLogInfo(n, "Operational", false, 0, 0, 0, "Circular", IsCriticalCoreLog(n), "Restored")).ToList();
        return await SetBatchEventLogsEnabledAsync(list, enable: true, skipCriticalWhenDisabling: false, saveBackupBeforeDisable: false, dryRun: dryRun, progress: progress, ct: ct).ConfigureAwait(false);
    }

    public (int DeletedCount, double FreedMb, int SkippedCount) CleanSelectedDiskLogs(IEnumerable<DiskLogFileInfo> files, bool dryRun)
    {
        int deleted = 0, skipped = 0;
        long bytes = 0;
        foreach (var f in files)
        {
            if (!f.IsSafeToClean || !File.Exists(f.FullPath))
            {
                skipped++;
                continue;
            }
            if (PathSafetyGuard.IsInsideWsocBase(f.FullPath, _logger.WorkspaceDir) ||
                DeepDriveScannerService.IsHardProtectedPath(f.FullPath, _logger.WorkspaceDir) ||
                DeepDriveScannerService.IsPersonalUserFolder(f.FullPath))
            {
                skipped++;
                continue;
            }
            try
            {
                var fi = new FileInfo(f.FullPath);
                if (DeepDriveScannerService.IsReparseOrCloudPlaceholder(fi.Attributes) ||
                    PathSafetyGuard.IsProtectedFileName(fi.Name) ||
                    !IsDiskLogOlderThanSafetyWindow(fi.LastWriteTime, 1.0))
                {
                    skipped++;
                    continue;
                }
                var len = fi.Length;
                if (!dryRun) fi.Delete();
                bytes += len;
                deleted++;
            }
            catch
            {
                skipped++;
            }
        }
        var mb = Math.Round(bytes / (1024d * 1024d), 2);
        _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, "LOGS",
            $"{(dryRun ? "Would clean" : "Cleaned")} {deleted} disk log files ({mb:N2} MB, {skipped} locked/recent/skipped).");
        return (deleted, mb, skipped);
    }

    public static async Task<string> ExportLogsCsvAsync(LogsScanSummary summary, string outputPath, CancellationToken ct = default)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Kind,NameOrPath,CategoryOrApp,Enabled,Records,SizeMb,MaxSizeMb,Mode");
        foreach (var l in summary.EventLogs)
            sb.AppendLine($"EventLog,\"{l.LogName}\",\"{l.Category}\",{l.IsEnabled},{l.RecordCount},{l.SizeMb:N2},{l.MaxSizeMb:N2},{l.LogMode}");
        foreach (var f in summary.ThirdPartyLogFiles)
            sb.AppendLine($"DiskLog,\"{f.FullPath}\",\"{f.SourceApp}\",True,0,{f.SizeMb:N2},0,File");
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(outputPath, sb.ToString(), ct).ConfigureAwait(false);
        return outputPath;
    }

    private static async Task<IReadOnlyList<WindowsEventLogInfo>> EnumerateEventLogsAsync(CancellationToken ct)
    {
        const string script =
            "try { " +
            "  $logs = @(Get-WinEvent -ListLog * -ErrorAction SilentlyContinue | ForEach-Object { " +
            "    @{ " +
            "      LogName=[string]$_.LogName; " +
            "      LogType=[string]$_.LogType; " +
            "      IsEnabled=[bool]$_.IsEnabled; " +
            "      RecordCount=$(if($null -ne $_.RecordCount){[long]$_.RecordCount}else{0}); " +
            "      SizeMb=$(if($null -ne $_.FileSize){[math]::Round([double]$_.FileSize/1MB,2)}else{0}); " +
            "      MaxSizeMb=$(if($null -ne $_.MaximumSizeInBytes){[math]::Round([double]$_.MaximumSizeInBytes/1MB,2)}else{0}); " +
            "      LogMode=[string]$_.LogMode; " +
            "      IsClassicLog=[bool]$_.IsClassicLog " +
            "    } }); " +
            "  ConvertTo-Json -InputObject $logs -Compress " +
            "} catch { Write-Output '[]' }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 45_000, ct: ct).ConfigureAwait(false);
        var json = res.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(json) || !json.StartsWith('['))
            return [];

        try
        {
            var raw = JsonSerializer.Deserialize<List<RawEventLog>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            return raw
                .Where(r => !string.IsNullOrWhiteSpace(r.LogName))
                .Select(r =>
                {
                    var name = r.LogName!;
                    var isCritical = CriticalCoreLogs.Contains(name);
                    var cat = name switch
                    {
                        "Security" or "System" or "Application" or "Setup" or "ForwardedEvents" => "Core Windows",
                        _ when name.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase) => "Windows Subsystem",
                        _ when name.StartsWith("Microsoft-", StringComparison.OrdinalIgnoreCase) => "Microsoft App",
                        _ when name.Contains("PowerShell", StringComparison.OrdinalIgnoreCase) => "PowerShell",
                        _ => "Third-Party / Custom"
                    };
                    return new WindowsEventLogInfo(
                        name, r.LogType ?? "Operational", r.IsEnabled, r.RecordCount,
                        r.SizeMb, r.MaxSizeMb, r.LogMode ?? "Circular", isCritical, cat, r.IsClassicLog);
                })
                .OrderByDescending(l => l.IsCriticalCore)
                .ThenByDescending(l => l.SizeMb)
                .ThenBy(l => l.LogName)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<DiskLogFileInfo> ScanDiskLogFiles(CancellationToken ct)
    {
        var list = new List<DiskLogFileInfo>();
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var roots = new (string Label, string Path, bool Safe, int MaxDepth)[]
        {
            ("Windows CBS/DISM Logs", Path.Combine(win, "Logs"), true, 2),
            ("Windows Panther (Setup)", Path.Combine(win, "Panther"), false, 2),
            ("Windows Temp Logs", Path.Combine(win, "Temp"), true, 2),
            ("User Temp Logs", Path.GetTempPath().TrimEnd('\\'), true, 2),
            ("WER Crash/Report Logs", Path.Combine(progData, @"Microsoft\Windows\WER"), true, 2),
            ("NVIDIA Logs", Path.Combine(progData, @"NVIDIA Corporation"), true, 2),
            ("ProgramData App Logs", progData, true, 2),
            ("LocalAppData App Logs", local, true, 2),
            ("Roaming App Logs", roaming, true, 2)
        };

        string[] exts = [".log", ".etl", ".dmp", ".tmp"];
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (label, root, safe, maxDepth) in roots)
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;
            WalkLogs(root, label, safe, maxDepth, 0, exts, seen, list);
            if (list.Count >= 1500) break;
        }

        return list.OrderByDescending(f => f.SizeMb).ToList();
    }

    private static void WalkLogs(
        string dir, string sourceLabel, bool safe, int maxDepth, int depth,
        string[] exts, HashSet<string> seen, List<DiskLogFileInfo> results)
    {
        if (depth > maxDepth || results.Count >= 1500) return;
        try
        {
            var di = new DirectoryInfo(dir);
            if (PathSafetyGuard.IsReparsePoint(di)) return;
            foreach (var fi in di.EnumerateFiles())
            {
                if (results.Count >= 1500) return;
                if (!exts.Contains(fi.Extension, StringComparer.OrdinalIgnoreCase)) continue;
                if (fi.Length < 4096) continue; // skip tiny <4KB noise
                if (!seen.Add(fi.FullName)) continue;
                var app = InferAppName(fi.FullName, sourceLabel);
                var safeFile = safe
                                    && !fi.FullName.Contains(@"\WSOC\", StringComparison.OrdinalIgnoreCase)
                                    && !fi.FullName.Contains(@"\Microsoft\Windows Defender\", StringComparison.OrdinalIgnoreCase)
                                    && !fi.Extension.Equals(".evtx", StringComparison.OrdinalIgnoreCase)
                                    && IsDiskLogOlderThanSafetyWindow(fi.LastWriteTime, 1.0)
                                    && !PathSafetyGuard.IsProtectedFileName(fi.Name);
                results.Add(new DiskLogFileInfo(
                    fi.Name, app, fi.FullName,
                    Math.Round(fi.Length / (1024d * 1024d), 2),
                    fi.LastWriteTime, safeFile));
            }
            if (depth < maxDepth)
            {
                foreach (var sub in di.EnumerateDirectories())
                {
                    if (PathSafetyGuard.IsReparsePoint(sub)) continue;
                    var n = sub.Name;
                    if (n.Equals("Packages", StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) && depth == 0 && !sourceLabel.Contains("WER"))
                    {
                        if (!sourceLabel.StartsWith("Windows", StringComparison.Ordinal))
                            continue;
                    }
                    WalkLogs(sub.FullName, sourceLabel, safe, maxDepth, depth + 1, exts, seen, results);
                }
            }
        }
        catch { }
    }

    private static string InferAppName(string fullPath, string fallback)
    {
        try
        {
            var parts = fullPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length - 1; i++)
            {
                if (parts[i].Equals("Local", StringComparison.OrdinalIgnoreCase) ||
                    parts[i].Equals("Roaming", StringComparison.OrdinalIgnoreCase) ||
                    parts[i].Equals("ProgramData", StringComparison.OrdinalIgnoreCase))
                {
                    if (i + 1 < parts.Length - 1)
                        return parts[i + 1];
                }
            }
        }
        catch { }
        return fallback;
    }

    private sealed class RawEventLog
    {
        public string? LogName { get; set; }
        public string? LogType { get; set; }
        public bool IsEnabled { get; set; }
        public long RecordCount { get; set; }
        public double SizeMb { get; set; }
        public double MaxSizeMb { get; set; }
        public string? LogMode { get; set; }
        public bool IsClassicLog { get; set; }
    }
}
