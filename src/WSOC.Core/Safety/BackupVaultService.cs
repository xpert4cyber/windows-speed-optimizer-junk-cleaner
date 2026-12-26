using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Wsoc.Core.Models;

namespace Wsoc.Core.Safety;

/// <summary>
/// Timestamped snapshot vault storing exact pre-edit registry values (CSV compatible with WSOC v2.0 .bat!),
/// active Power Plan GUID, and NTFS fsutil behavior state for lossless rollback and dry-run diff previews.
/// </summary>
public sealed class BackupVaultService
{
    private readonly WsocLogger _logger;
    private readonly object _lock = new();
    private string? _activeRunDir;
    private readonly HashSet<string> _recordedKeys = new(StringComparer.OrdinalIgnoreCase);

    public BackupVaultService(WsocLogger logger)
    {
        _logger = logger;
    }

    public string? ActiveRunDirectory => _activeRunDir;

    public async Task<string> EnsureRunBackupAsync(
        string powerPlanGuid,
        string powerPlanName,
        string reason = "WSOC Optimization Run",
        CancellationToken ct = default)
    {
        lock (_lock)
        {
            if (_activeRunDir is not null && Directory.Exists(_activeRunDir))
                return _activeRunDir;
        }

        var dirName = $"Backup_{DateTime.Now:yyyyMMdd_HHmmss}";
        var dirPath = Path.Combine(_logger.BackupsDir, dirName);
        Directory.CreateDirectory(dirPath);

        var mem = await QueryFsutilNumberAsync("MemoryUsage", ct).ConfigureAwait(false);
        var la = await QueryFsutilNumberAsync("DisableLastAccess", ct).ConfigureAwait(false);
        var d83 = await QueryFsutilNumberAsync("Disable8dot3", ct).ConfigureAwait(false);

        var meta = new BackupStateMetadata(
            DateTime.Now.ToString("o"),
            powerPlanGuid,
            powerPlanName,
            mem,
            la,
            d83,
            "3.0.0",
            reason);

        var json = JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(Path.Combine(dirPath, "system_state.json"), json, Encoding.UTF8, ct)
            .ConfigureAwait(false);

        var csvPath = Path.Combine(dirPath, "reg_backup.csv");
        if (!File.Exists(csvPath))
        {
            await File.WriteAllTextAsync(csvPath, "HivePath,Name,Existed,Type,Value" + Environment.NewLine, Encoding.UTF8, ct)
                .ConfigureAwait(false);
        }

        lock (_lock)
        {
            _activeRunDir = dirPath;
            _recordedKeys.Clear();
        }

        _logger.Info("VAULT", $"Initialized reversible backup snapshot: {dirPath}");
        return dirPath;
    }

    public void ResetSession()
    {
        lock (_lock)
        {
            _activeRunDir = null;
            _recordedKeys.Clear();
        }
    }

    public async Task<bool> BackupAndSetRegistryAsync(
        string hivePath,
        string valueName,
        RegistryValueKind kind,
        object newValue,
        bool dryRun,
        string moduleId,
        string powerPlanGuid = "",
        string powerPlanName = "",
        CancellationToken ct = default)
    {
        var displayType = kind switch
        {
            RegistryValueKind.DWord => "REG_DWORD",
            RegistryValueKind.QWord => "REG_QWORD",
            RegistryValueKind.ExpandString => "REG_EXPAND_SZ",
            RegistryValueKind.MultiString => "REG_MULTI_SZ",
            _ => "REG_SZ"
        };

        if (dryRun)
        {
            _logger.DryRun(moduleId, $"Would set {hivePath}\\{valueName} ({displayType}) = {newValue}");
            return true;
        }

        var dir = await EnsureRunBackupAsync(powerPlanGuid, powerPlanName, $"Module {moduleId}", ct).ConfigureAwait(false);
        var dedupKey = $"{hivePath}|{valueName}";

        try
        {
            var (baseKey, subKeyPath) = SplitHivePath(hivePath);
            using var existingKey = baseKey.OpenSubKey(subKeyPath, writable: false);

            var shouldRecord = false;
            lock (_lock)
            {
                if (_recordedKeys.Add(dedupKey))
                    shouldRecord = true;
            }

            if (shouldRecord)
            {
                var existed = "0";
                var oldType = "";
                var oldVal = "";

                if (existingKey is not null && existingKey.GetValueNames().Contains(valueName, StringComparer.OrdinalIgnoreCase))
                {
                    existed = "1";
                    var oldKind = existingKey.GetValueKind(valueName);
                    oldType = oldKind.ToString();
                    var raw = existingKey.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    oldVal = raw?.ToString() ?? "";
                }

                var csvLine = string.Join(",",
                    CsvEscape(hivePath),
                    CsvEscape(valueName),
                    CsvEscape(existed),
                    CsvEscape(oldType),
                    CsvEscape(oldVal));

                lock (_lock)
                {
                    File.AppendAllText(Path.Combine(dir, "reg_backup.csv"), csvLine + Environment.NewLine, Encoding.UTF8);
                }
            }

            using var writeKey = baseKey.CreateSubKey(subKeyPath, writable: true);
            writeKey.SetValue(valueName, newValue, kind);
            _logger.Ok(moduleId, $"Set {hivePath}\\{valueName} = {newValue}");
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            _logger.Warn(moduleId, $"Access denied setting {hivePath}\\{valueName} (Administrator elevation required).");
            return false;
        }
        catch (Exception ex)
        {
            _logger.Warn(moduleId, $"Failed setting {hivePath}\\{valueName}: {ex.Message}");
            return false;
        }
    }

    public IReadOnlyList<BackupRecord> ListBackups()
    {
        var list = new List<BackupRecord>();
        if (!Directory.Exists(_logger.BackupsDir)) return list;

        foreach (var dir in Directory.GetDirectories(_logger.BackupsDir).OrderByDescending(Path.GetFileName))
        {
            var meta = ReadMetadata(dir);
            var entries = ReadCsvEntries(dir);
            var name = Path.GetFileName(dir);
            var created = DateTime.TryParse(meta?.CreatedAt, out var dt)
                ? dt
                : Directory.GetCreationTime(dir);

            list.Add(new BackupRecord(
                dir,
                name,
                created,
                entries.Count,
                meta?.PowerPlanGuid ?? "",
                meta?.PowerPlanName ?? "",
                meta?.Reason ?? "Optimization Snapshot",
                entries,
                meta));
        }

        return list;
    }

    public async Task<IReadOnlyList<string>> RestoreBackupAsync(string backupDir, bool dryRun, CancellationToken ct = default)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(backupDir) || !Directory.Exists(backupDir))
        {
            results.Add("[WARN] Backup directory not found.");
            return results;
        }

        var prefix = dryRun ? "[DRY-RUN]" : "[OK]";
        var entries = ReadCsvEntries(backupDir);
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (dryRun)
            {
                var action = entry.Existed == "0"
                    ? $"Would remove WSOC-created value: {entry.HivePath}\\{entry.Name}"
                    : $"Would restore: {entry.HivePath}\\{entry.Name} = {entry.Value} ({entry.Type})";
                _logger.DryRun("RESTORE", action);
                results.Add($"{prefix} {action}");
                continue;
            }

            try
            {
                var (baseKey, subKeyPath) = SplitHivePath(entry.HivePath);
                using var key = baseKey.OpenSubKey(subKeyPath, writable: true);
                if (entry.Existed == "0")
                {
                    if (key is not null)
                    {
                        key.DeleteValue(entry.Name, throwOnMissingValue: false);
                        var msg = $"Removed WSOC-created value: {entry.HivePath}\\{entry.Name}";
                        _logger.Ok("RESTORE", msg);
                        results.Add($"{prefix} {msg}");
                    }
                }
                else
                {
                    using var writeKey = key ?? baseKey.CreateSubKey(subKeyPath, writable: true);
                    var (kind, typedVal) = ConvertRegistryValue(entry.Type, entry.Value);
                    writeKey.SetValue(entry.Name, typedVal, kind);
                    var msg = $"Restored: {entry.HivePath}\\{entry.Name} = {entry.Value}";
                    _logger.Ok("RESTORE", msg);
                    results.Add($"{prefix} {msg}");
                }
            }
            catch (Exception ex)
            {
                var msg = $"Failed restoring {entry.HivePath}\\{entry.Name}: {ex.Message}";
                _logger.Warn("RESTORE", msg);
                results.Add($"[WARN] {msg}");
            }
        }

        var meta = ReadMetadata(backupDir);
        if (meta is not null)
        {
            if (Guid.TryParse(meta.PowerPlanGuid, out _))
            {
                if (dryRun)
                {
                    var msg = $"Would restore active Power Plan GUID: {meta.PowerPlanGuid}";
                    _logger.DryRun("RESTORE", msg);
                    results.Add($"{prefix} {msg}");
                }
                else
                {
                    var res = await ProcessRunner.RunAsync(
                        ProcessRunner.System32Tool("powercfg.exe"),
                        ["/setactive", meta.PowerPlanGuid],
                        15_000,
                        ct: ct).ConfigureAwait(false);
                    var msg = res.ExitCode == 0
                        ? $"Restored active Power Plan GUID: {meta.PowerPlanGuid}"
                        : $"Could not restore Power Plan GUID ({meta.PowerPlanGuid}): exit {res.ExitCode}";
                    _logger.Log(res.ExitCode == 0 ? LogLevel.Ok : LogLevel.Warn, "RESTORE", msg);
                    results.Add(msg);
                }
            }

            await RestoreFsutilSettingAsync("memoryusage", "MemoryUsage", meta.FsutilMemoryUsage, dryRun, results, ct).ConfigureAwait(false);
            await RestoreFsutilSettingAsync("disablelastaccess", "DisableLastAccess", meta.FsutilDisableLastAccess, dryRun, results, ct).ConfigureAwait(false);
            await RestoreFsutilSettingAsync("disable8dot3", "Disable8dot3", meta.FsutilDisable8dot3, dryRun, results, ct).ConfigureAwait(false);
        }

        return results;
    }

    public bool DeleteBackup(string backupDir)
    {
        try
        {
            var fullTarget = Path.GetFullPath(backupDir).TrimEnd('\\');
            var fullRoot = Path.GetFullPath(_logger.BackupsDir).TrimEnd('\\');
            if (!fullTarget.StartsWith(fullRoot + "\\", StringComparison.OrdinalIgnoreCase))
                return false;

            if (Directory.Exists(fullTarget))
            {
                Directory.Delete(fullTarget, recursive: true);
                _logger.Info("VAULT", $"Deleted backup snapshot: {Path.GetFileName(fullTarget)}");
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            _logger.Warn("VAULT", $"Failed deleting backup: {ex.Message}");
            return false;
        }
    }

    private async Task RestoreFsutilSettingAsync(
        string verb,
        string label,
        string value,
        bool dryRun,
        List<string> results,
        CancellationToken ct)
    {
        if (!Regex.IsMatch(value ?? "", @"^\d+$")) return;
        if (dryRun)
        {
            var msg = $"Would restore fsutil {label} = {value}";
            _logger.DryRun("RESTORE", msg);
            results.Add($"[DRY-RUN] {msg}");
            return;
        }

        var res = await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("fsutil.exe"),
            ["behavior", "set", verb, value!],
            15_000,
            ct: ct).ConfigureAwait(false);
        var ok = res.ExitCode == 0;
        var outMsg = ok ? $"Restored fsutil {label} = {value}" : $"Failed restoring fsutil {label}: exit {res.ExitCode}";
        _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, "RESTORE", outMsg);
        results.Add(outMsg);
    }

    public static async Task<string> QueryFsutilNumberAsync(string parameter, CancellationToken ct = default)
    {
        var res = await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("fsutil.exe"),
            ["behavior", "query", parameter],
            10_000,
            ct: ct).ConfigureAwait(false);

        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.StdOut)) return "";
        var match = Regex.Match(res.StdOut, @"[=:]\s*(\d+)");
        return match.Success ? match.Groups[1].Value : "";
    }

    public static (RegistryKey BaseKey, string SubKeyPath) SplitHivePath(string hivePath)
    {
        if (hivePath.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase) ||
            hivePath.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.OrdinalIgnoreCase))
        {
            var idx = hivePath.IndexOf('\\');
            return (Registry.CurrentUser, hivePath[(idx + 1)..]);
        }
        if (hivePath.StartsWith(@"HKLM\", StringComparison.OrdinalIgnoreCase) ||
            hivePath.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.OrdinalIgnoreCase))
        {
            var idx = hivePath.IndexOf('\\');
            return (Registry.LocalMachine, hivePath[(idx + 1)..]);
        }
        throw new ArgumentException($"Unsupported registry hive path: {hivePath}");
    }

    public static (RegistryValueKind Kind, object Value) ConvertRegistryValue(string typeName, string rawValue)
    {
        return typeName switch
        {
            "DWord" or "REG_DWORD" => (RegistryValueKind.DWord, int.TryParse(rawValue, out var d) ? d : 0),
            "QWord" or "REG_QWORD" => (RegistryValueKind.QWord, long.TryParse(rawValue, out var q) ? q : 0L),
            "ExpandString" or "REG_EXPAND_SZ" => (RegistryValueKind.ExpandString, rawValue),
            _ => (RegistryValueKind.String, rawValue ?? "")
        };
    }

    private static BackupStateMetadata? ReadMetadata(string dir)
    {
        var metaPath = Path.Combine(dir, "system_state.json");
        if (!File.Exists(metaPath)) return null;
        try
        {
            var json = File.ReadAllText(metaPath, Encoding.UTF8);
            return JsonSerializer.Deserialize<BackupStateMetadata>(json);
        }
        catch
        {
            return null;
        }
    }

    public static IReadOnlyList<RegistryBackupEntry> ReadCsvEntries(string dir)
    {
        var csvPath = Path.Combine(dir, "reg_backup.csv");
        var list = new List<RegistryBackupEntry>();
        if (!File.Exists(csvPath)) return list;

        try
        {
            var lines = File.ReadAllLines(csvPath, Encoding.UTF8);
            foreach (var line in lines.Skip(1))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var cols = ParseCsvLine(line);
                if (cols.Count >= 5)
                    list.Add(new RegistryBackupEntry(cols[0], cols[1], cols[2], cols[3], cols[4]));
            }
        }
        catch
        {
            // Ignore malformed backup entries safely
        }
        return list;
    }

    private static string CsvEscape(string s)
    {
        if (s.Contains('"') || s.Contains(',') || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                fields.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }
        fields.Add(sb.ToString());
        return fields;
    }
}
