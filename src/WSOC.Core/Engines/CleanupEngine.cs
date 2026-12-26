using System.Diagnostics;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;
using Wsoc.Core.Telemetry;

namespace Wsoc.Core.Engines;

public sealed class CleanupEngine
{
    private readonly WsocLogger _logger;

    public CleanupEngine(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<ModuleExecutionResult> RunModuleAsync(string moduleId, SystemSnapshot snapshot, RunOptions options)
    {
        var id = moduleId.Trim().ToUpperInvariant();
        var displayCode = ModuleCatalog.ToDisplayCode(id);
        var desc = ModuleCatalog.AllModules.FirstOrDefault(m => m.Id == displayCode);
        var name = desc?.Name ?? displayCode;
        var sw = Stopwatch.StartNew();
        var details = new List<string>();
        long bytes = 0;
        int items = 0;
        int skipped = 0;
        bool ok = true;

        _logger.Section(id, name);

        try
        {
            switch (id)
            {
                case "A":
                {
                    var winTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp");
                    var userTemp = Path.GetTempPath().TrimEnd('\\');
                    var localTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
                    var dpf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Downloaded Program Files");

                    var specs = new List<(string Label, string Dir, double MinAgeHours, string Filter)>
                    {
                        ("Windows Temp", winTemp, 1, "*"),
                        ("User Temp", userTemp, 1, "*")
                    };
                    if (!userTemp.Equals(localTemp, StringComparison.OrdinalIgnoreCase))
                        specs.Add(("LocalAppData Temp", localTemp, 1, "*"));
                    if (Directory.Exists(dpf))
                        specs.Add(("Downloaded Program Files", dpf, 0, "*"));

                    (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);
                    break;
                }
                case "B":
                {
                    var running = GetRunningBrowserNames();
                    if (running.Count > 0)
                    {
                        var info = $"Running browsers ({string.Join(", ", running)}) — locked cache files will be skipped safely.";
                        _logger.Info(id, info);
                        details.Add(info);
                    }
                    var specs = DiscoverBrowserCacheSpecs();
                    if (specs.Count == 0)
                    {
                        _logger.Skip(id, "No supported browser cache directories found.");
                        details.Add("No supported browser cache directories found.");
                    }
                    else
                    {
                        (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);
                    }
                    break;
                }
                case "C":
                {
                    var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                    var specs = new List<(string, string, double, string)>
                    {
                        ("Kernel Minidumps", Path.Combine(win, "Minidump"), 0, "*"),
                        ("LiveKernelReports", Path.Combine(win, "LiveKernelReports"), 0, "*.dmp"),
                        ("User CrashDumps", Path.Combine(local, "CrashDumps"), 0, "*"),
                        ("WER ReportArchive", Path.Combine(progData, @"Microsoft\Windows\WER\ReportArchive"), 0, "*"),
                        ("WER ReportQueue", Path.Combine(progData, @"Microsoft\Windows\WER\ReportQueue"), 0, "*"),
                        ("WER Temp", Path.Combine(progData, @"Microsoft\Windows\WER\Temp"), 0, "*"),
                        ("User WER Archive", Path.Combine(local, @"Microsoft\Windows\WER\ReportArchive"), 0, "*"),
                        ("User WER Queue", Path.Combine(local, @"Microsoft\Windows\WER\ReportQueue"), 0, "*")
                    };
                    (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);

                    var memDmp = Path.Combine(win, "MEMORY.DMP");
                    var dmpRes = CleanSingleFileSafe(id, "Full Kernel MEMORY.DMP", memDmp, options.DryRun);
                    bytes += dmpRes.BytesProcessed;
                    items += dmpRes.FileCount;
                    skipped += dmpRes.SkippedCount;
                    if (!string.IsNullOrEmpty(dmpRes.StatusMessage)) details.Add(dmpRes.StatusMessage);
                    break;
                }
                case "D":
                {
                    var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var wuDownload = Path.Combine(win, @"SoftwareDistribution\Download");
                    if (snapshot.PendingReboot)
                    {
                        const string msg = "Pending Windows Update reboot detected — keeping SoftwareDistribution\\Download to protect staged updates.";
                        _logger.Skip(id, msg);
                        details.Add(msg);
                    }
                    else if (options.DryRun)
                    {
                        (bytes, items, skipped) = ExecuteSpecs(id, [("Windows Update Download Cache", wuDownload, 0, "*")], options, details);
                    }
                    else
                    {
                        var wuWas = await StopServiceIfRunningAsync(id, "wuauserv", options.CancellationToken).ConfigureAwait(false);
                        var bitsWas = await StopServiceIfRunningAsync(id, "bits", options.CancellationToken).ConfigureAwait(false);
                        try
                        {
                            (bytes, items, skipped) = ExecuteSpecs(id, [("Windows Update Download Cache", wuDownload, 0, "*")], options, details);
                        }
                        finally
                        {
                            await RestoreServiceAsync(id, "bits", bitsWas, options.CancellationToken).ConfigureAwait(false);
                            await RestoreServiceAsync(id, "wuauserv", wuWas, options.CancellationToken).ConfigureAwait(false);
                        }
                    }

                    if (options.DryRun)
                    {
                        _logger.DryRun(id, "Would run Delete-DeliveryOptimizationCache -Force.");
                        details.Add("Would clear Delivery Optimization cache.");
                    }
                    else
                    {
                        var doRes = await ProcessRunner.RunPowerShellAsync(
                            "try { Delete-DeliveryOptimizationCache -Force -ErrorAction Stop; 'OK|Delivery Optimization cache cleared.' } " +
                            "catch { 'INFO|Delivery Optimization skipped/empty: ' + $_.Exception.Message }",
                            45_000, ct: options.CancellationToken).ConfigureAwait(false);
                        var line = doRes.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "Delivery Optimization checked.";
                        details.Add(line.Contains('|') ? line[(line.IndexOf('|') + 1)..] : line);
                        if (line.StartsWith("OK|", StringComparison.Ordinal)) _logger.Ok(id, line[3..]);
                        else _logger.Info(id, line.Contains('|') ? line[(line.IndexOf('|') + 1)..] : line);
                    }
                    break;
                }
                case "E":
                {
                    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var specs = new List<(string, string, double, string)>
                    {
                        ("Windows INetCache", Path.Combine(local, @"Microsoft\Windows\INetCache"), 1, "*"),
                        ("Windows Caches", Path.Combine(local, @"Microsoft\Windows\Caches"), 24, "*.db"),
                        ("Explorer Temp Files", Path.Combine(local, @"Microsoft\Windows\Explorer"), 0, "*.tmp")
                    };
                    (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);

                    if (options.DryRun)
                    {
                        _logger.DryRun(id, "Would refresh Shell icon association cache (ie4uinit.exe -show).");
                        details.Add("Would refresh Shell icon cache.");
                    }
                    else
                    {
                        var exe = ProcessRunner.System32Tool("ie4uinit.exe");
                        if (File.Exists(exe))
                        {
                            await ProcessRunner.RunAsync(exe, ["-show"], 15_000, ct: options.CancellationToken).ConfigureAwait(false);
                            _logger.Ok(id, "Refreshed Shell icon cache (ie4uinit -show).");
                            details.Add("Refreshed Shell icon cache.");
                        }
                    }
                    break;
                }
                case "F":
                {
                    var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var specs = new List<(string, string, double, string)>
                    {
                        ("Windows FontCache", Path.Combine(win, @"ServiceProfiles\LocalService\AppData\Local\FontCache"), 0, "*.dat"),
                        ("Store LocalCache", Path.Combine(local, @"Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalCache"), 0, "*")
                    };
                    if (options.DryRun)
                    {
                        (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);
                    }
                    else
                    {
                        var fcWas = await StopServiceIfRunningAsync(id, "FontCache", options.CancellationToken).ConfigureAwait(false);
                        try
                        {
                            (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);
                        }
                        finally
                        {
                            await RestoreServiceAsync(id, "FontCache", fcWas, options.CancellationToken).ConfigureAwait(false);
                        }
                    }
                    break;
                }
                case "G":
                {
                    var specs = DiscoverShaderCacheSpecs(minAgeHours: 720);
                    (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);
                    break;
                }
                case "H":
                {
                    var sysDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
                    var hPath = Path.Combine(sysDrive + "\\", "hiberfil.sys");
                    var exists = File.Exists(hPath);
                    double sizeGb = 0;
                    if (exists)
                    {
                        try { sizeGb = Math.Round(new FileInfo(hPath).Length / (1024d * 1024d * 1024d), 2); } catch { }
                    }
                    var hiberboot = ReadDword(@"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled");
                    if (!exists)
                    {
                        const string msg = "Hibernation is currently disabled (hiberfil.sys not present).";
                        _logger.Info(id, msg);
                        details.Add(msg);
                    }
                    else
                    {
                        var msg = $"hiberfil.sys size: {sizeGb:N2} GB | Fast Startup (HiberbootEnabled): {hiberboot?.ToString() ?? "Default"} | Role: {snapshot.PowerRole}";
                        _logger.Info(id, msg);
                        details.Add(msg);
                        if (snapshot.IsLaptop)
                        {
                            const string lMsg = "Laptop/Battery detected — preserving Hibernation to protect sleep & battery states.";
                            _logger.Ok(id, lMsg);
                            details.Add(lMsg);
                        }
                        else if (options.AllowDisableHibernationDesktop && !options.DryRun)
                        {
                            var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("powercfg.exe"), ["/h", "off"], 15_000, ct: options.CancellationToken).ConfigureAwait(false);
                            if (r.ExitCode == 0)
                            {
                                bytes = (long)(sizeGb * 1024d * 1024d * 1024d);
                                var oMsg = $"Disabled Hibernation on Desktop (reclaimed ~{sizeGb:N2} GB).";
                                _logger.Ok(id, oMsg);
                                details.Add(oMsg);
                            }
                        }
                        else
                        {
                            var dMsg = options.DryRun
                                ? $"Desktop detected: optional disable could reclaim ~{sizeGb:N2} GB."
                                : "Kept current Hibernation state (enable 'Disable Hibernation on Desktop' toggle if desired).";
                            _logger.Log(options.DryRun ? LogLevel.DryRun : LogLevel.Skip, id, dMsg);
                            details.Add(dMsg);
                        }
                    }
                    break;
                }
                case "I":
                {
                    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                    (bytes, items, skipped) = ExecuteSpecs(id,
                        [("Windows Search LocalCache", Path.Combine(local, @"Packages\Microsoft.Windows.Search_cw5n1h2txyewy\LocalCache"), 0, "*")],
                        options, details);

                    var wSearch = await GetServiceStatusTextAsync("WSearch", options.CancellationToken).ConfigureAwait(false);
                    var dbPaths = new[]
                    {
                        Path.Combine(progData, @"Microsoft\Search\Data\Applications\Windows\Windows.db"),
                        Path.Combine(progData, @"Microsoft\Search\Data\Applications\Windows\Windows.edb")
                    };
                    var found = false;
                    foreach (var db in dbPaths)
                    {
                        if (!File.Exists(db)) continue;
                        found = true;
                        var gb = Math.Round(new FileInfo(db).Length / (1024d * 1024d * 1024d), 2);
                        var info = $"WSearch: {wSearch} | Index DB ({Path.GetFileName(db)}): {gb:N2} GB";
                        _logger.Info(id, info);
                        details.Add(info);
                        if (gb > 4.0)
                        {
                            const string warn = "Search index exceeds 4 GB — rebuild cleanly via Control Panel -> Indexing Options -> Advanced -> Rebuild.";
                            _logger.Warn(id, warn);
                            details.Add(warn);
                        }
                    }
                    if (!found)
                    {
                        var info = $"WSearch: {wSearch} | Index DB not in default path.";
                        _logger.Info(id, info);
                        details.Add(info);
                    }
                    break;
                }
                case "J":
                {
                    var res = await ProcessRunner.RunPowerShellAsync(
                        "$dry = ($env:WSOC_DRYRUN -eq '1'); $tot=[long]0; $cnt=0; $out=@(); " +
                        "$protected = @('Security','System','Application','Setup','Microsoft-Windows-Windows Defender/Operational','Microsoft-Windows-PowerShell/Operational','Microsoft-Windows-Sysmon/Operational'); " +
                        "$big = Get-WinEvent -ListLog * -EA SilentlyContinue | Where-Object { $_.RecordCount -gt 0 -and $_.FileSize -gt 20MB -and ($protected -notcontains $_.LogName) } | Sort-Object FileSize -Descending; " +
                        "if (-not $big) { $out += 'OK|No oversized (>20 MB) non-critical event logs found.' } else { " +
                        "  foreach ($el in $big) { $mb=[math]::Round($el.FileSize/1MB,2); " +
                        "    if ($dry) { $out += ('DRY|Would trim bloated log: ' + $el.LogName + ' (' + $mb + ' MB)'); $tot+=$el.FileSize; $cnt++ } " +
                        "    else { try { & wevtutil.exe cl $el.LogName 2>$null; if ($LASTEXITCODE -eq 0) { $out += ('OK|Cleared bloated log: ' + $el.LogName + ' (' + $mb + ' MB)'); $tot+=$el.FileSize; $cnt++ } else { $out += ('SKIP|Protected log skipped: ' + $el.LogName) } } catch { $out += ('SKIP|Skipped: ' + $el.LogName) } } " +
                        "  } }; " +
                        "$out += ('STAT|' + $tot + '|' + $cnt); $out",
                        45_000,
                        new Dictionary<string, string> { ["WSOC_DRYRUN"] = options.DryRun ? "1" : "0" },
                        ct: options.CancellationToken).ConfigureAwait(false);

                    foreach (var line in res.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (line.StartsWith("STAT|", StringComparison.Ordinal))
                        {
                            var pts = line.Split('|');
                            if (pts.Length >= 3) { long.TryParse(pts[1], out bytes); int.TryParse(pts[2], out items); }
                        }
                        else if (line.Contains('|'))
                        {
                            var sep = line.IndexOf('|');
                            var tag = line[..sep];
                            var text = line[(sep + 1)..];
                            details.Add(text);
                            _logger.Log(tag switch { "DRY" => LogLevel.DryRun, "SKIP" => LogLevel.Skip, _ => LogLevel.Ok }, id, text);
                        }
                    }
                    break;
                }
                case "K":
                {
                    if (options.DryRun)
                    {
                        const string msg = "Would configure cleanmgr StateFlags0100 (explicitly locking DownloadsFolder=0 and D3D Shader Cache=0) and run cleanmgr /sagerun:100.";
                        _logger.DryRun(id, msg);
                        details.Add(msg);
                    }
                    else
                    {
                        ConfigureSafeCleanmgrFlags();
                        _logger.Info(id, "Running cleanmgr.exe /sagerun:100 (180s watchdog; Downloads protected)...");
                        var cmRes = await ProcessRunner.RunAsync(
                            ProcessRunner.System32Tool("cleanmgr.exe"),
                            ["/sagerun:100"],
                            180_000,
                            ct: options.CancellationToken).ConfigureAwait(false);
                        var msg = cmRes.TimedOut
                            ? "cleanmgr exceeded 180s watchdog and was stopped cleanly."
                            : (cmRes.ExitCode == 0 ? "cleanmgr /sagerun:100 completed safely." : $"cleanmgr exited with code {cmRes.ExitCode}.");
                        _logger.Log(cmRes.TimedOut ? LogLevel.Warn : LogLevel.Ok, id, msg);
                        details.Add(msg);
                    }
                    break;
                }
                case "L":
                {
                    var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    var specs = new List<(string, string, double, string)>
                    {
                        ("VS Code Cache", Path.Combine(appData, @"Code\Cache"), 0, "*"),
                        ("VS Code CachedData", Path.Combine(appData, @"Code\CachedData"), 0, "*"),
                        ("VS Code CachedVSIXs", Path.Combine(appData, @"Code\CachedExtensionVSIXs"), 0, "*"),
                        ("VS Code Code Cache", Path.Combine(appData, @"Code\Code Cache"), 0, "*"),
                        ("VS Code GPUCache", Path.Combine(appData, @"Code\GPUCache"), 0, "*"),
                        ("Discord Cache", Path.Combine(appData, @"discord\Cache"), 0, "*"),
                        ("Discord Code Cache", Path.Combine(appData, @"discord\Code Cache"), 0, "*"),
                        ("Discord GPUCache", Path.Combine(appData, @"discord\GPUCache"), 0, "*"),
                        ("Teams Classic Cache", Path.Combine(appData, @"Microsoft\Teams\Cache"), 0, "*"),
                        ("Teams New EBWebView Cache", Path.Combine(local, @"Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\Default\Cache"), 0, "*"),
                        ("Steam HTML Cache", Path.Combine(local, @"Steam\htmlcache\Cache"), 0, "*"),
                        ("ElevatedDiagnostics", Path.Combine(local, "ElevatedDiagnostics"), 0, "*")
                    };
                    if (options.IncludeDevCaches)
                    {
                        specs.Add(("Pip Cache", Path.Combine(local, @"pip\cache"), 0, "*"));
                        specs.Add(("NuGet v3 Cache", Path.Combine(local, @"NuGet\v3-cache"), 0, "*"));
                        specs.Add(("NPM Cache", Path.Combine(local, "npm-cache"), 0, "*"));
                    }
                    (bytes, items, skipped) = ExecuteSpecs(id, specs, options, details);
                    break;
                }
                case "M":
                {
                    var arg = options.DryRun ? "/AnalyzeComponentStore" : "/StartComponentCleanup";
                    var timeoutMs = options.DryRun ? 90_000 : 240_000;
                    _logger.Info(id, $"Running Dism.exe /Online /Cleanup-Image {arg} (watchdog {timeoutMs / 1000}s)...");
                    var dRes = await ProcessRunner.RunAsync(
                        ProcessRunner.System32Tool("Dism.exe"),
                        ["/Online", "/Cleanup-Image", arg],
                        timeoutMs,
                        ct: options.CancellationToken).ConfigureAwait(false);
                    var msg = dRes.TimedOut
                        ? $"DISM {arg} exceeded {timeoutMs / 1000}s watchdog (deep WinSxS scan can take several minutes on busy SSDs — safe to retry standalone)."
                        : (dRes.ExitCode == 0 ? $"DISM {arg} completed successfully." : $"DISM {arg} exited with code {dRes.ExitCode} (requires Administrator).");
                    ok = dRes.ExitCode == 0 && !dRes.TimedOut;
                    _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, id, msg);
                    details.Add(msg);
                    if (!string.IsNullOrWhiteSpace(dRes.StdOut))
                    {
                        foreach (var l in dRes.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                     .Where(s => s.Contains("Size", StringComparison.OrdinalIgnoreCase) ||
                                                 s.Contains("Reclaim", StringComparison.OrdinalIgnoreCase) ||
                                                 s.Contains("Cleanup", StringComparison.OrdinalIgnoreCase))
                                     .Take(8))
                        {
                            details.Add(l.Trim());
                        }
                    }
                    break;
                }
                case "R":
                {
                    if (options.DryRun)
                    {
                        long rbTotal = 0;
                        foreach (var d in DriveInfo.GetDrives().Where(dr => dr.DriveType == DriveType.Fixed && dr.IsReady))
                        {
                            var rb = Path.Combine(d.Name, "$Recycle.Bin");
                            if (!Directory.Exists(rb)) continue;
                            var r = ScanDirectory(id, $"Recycle Bin ({d.Name.TrimEnd('\\')})", rb, 0, "*", dryRun: true);
                            rbTotal += r.BytesProcessed;
                            items += r.FileCount;
                            skipped += r.SkippedCount;
                        }
                        bytes = rbTotal;
                        var msg = $"Recycle Bin across all fixed drives: {rbTotal / (1024d * 1024d):N2} MB ({items} files)";
                        _logger.DryRun(id, msg);
                        details.Add(msg);
                    }
                    else
                    {
                        var r = await ProcessRunner.RunPowerShellAsync(
                            "try { Clear-RecycleBin -Force -ErrorAction SilentlyContinue; 'OK|Emptied Recycle Bin cleanly across all drives.' } " +
                            "catch { 'WARN|' + $_.Exception.Message }",
                            30_000, ct: options.CancellationToken).ConfigureAwait(false);
                        var line = r.StdOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "Recycle Bin cleared.";
                        var text = line.Contains('|') ? line[(line.IndexOf('|') + 1)..] : line;
                        _logger.Log(line.StartsWith("WARN|", StringComparison.Ordinal) ? LogLevel.Warn : LogLevel.Ok, id, text);
                        details.Add(text);
                    }
                    break;
                }
                case "Z":
                {
                    var prefetch = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");
                    (bytes, items, skipped) = ExecuteSpecs(id, [("Stale Prefetch (30+ days only)", prefetch, 720, "*.pf")], options, details);
                    var (pending, reasons) = SystemDetector.DetectPendingReboot();
                    var rMsg = pending
                        ? $"Pending system reboot detected ({string.Join("; ", reasons)}). Restart Windows to finalize updates."
                        : "No pending reboot flags detected.";
                    _logger.Log(pending ? LogLevel.Warn : LogLevel.Ok, id, rMsg);
                    details.Add(rMsg);
                    break;
                }
                default:
                    ok = false;
                    details.Add($"Unknown cleanup module ID: {id}");
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            ok = false;
            _logger.Warn(id, "Operation cancelled by user.");
            details.Add("Cancelled by user.");
        }
        catch (Exception ex)
        {
            ok = false;
            _logger.Error(id, ex.Message);
            details.Add(ex.Message);
        }

        sw.Stop();
        var mb = bytes / (1024d * 1024d);
        var summary = options.DryRun
            ? $"{mb:N2} MB reclaimable ({items} items)"
            : (bytes > 0 || items > 0 ? $"{mb:N2} MB cleaned ({items} items, {skipped} skipped)" : (details.FirstOrDefault() ?? "Completed"));

        return new ModuleExecutionResult(id, name, ok, options.DryRun, bytes, items, skipped, sw.Elapsed, summary, details);
    }

    public CleanupTargetResult ScanDirectory(
        string moduleId,
        string label,
        string rootPath,
        double minAgeHours,
        string filter,
        bool dryRun,
        bool allowSystemProtectedForTest = false)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
            return new CleanupTargetResult(moduleId, label, rootPath, 0, 0, 0, dryRun, false, "Not present");

        string fullRoot;
        try
        {
            fullRoot = Path.GetFullPath(rootPath).TrimEnd('\\');
        }
        catch
        {
            return new CleanupTargetResult(moduleId, label, rootPath, 0, 0, 0, dryRun, true, "Invalid path blocked");
        }

        if (!allowSystemProtectedForTest && PathSafetyGuard.IsProtectedRoot(fullRoot, _logger.WorkspaceDir))
        {
            _logger.Blocked(moduleId, $"Protected path refused: {fullRoot}");
            return new CleanupTargetResult(moduleId, label, fullRoot, 0, 0, 0, dryRun, true, "Blocked: protected path");
        }

        var cutoff = minAgeHours > 0 ? DateTime.Now.AddHours(-minAgeHours) : DateTime.MaxValue;
        long totalBytes = 0;
        int fileCount = 0;
        int skipped = 0;

        var stack = new Stack<string>();
        var subDirs = new List<string>();
        stack.Push(fullRoot);

        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            if (PathSafetyGuard.IsInsideWsocBase(cur, _logger.WorkspaceDir))
                continue;

            try
            {
                var di = new DirectoryInfo(cur);
                if (PathSafetyGuard.IsReparsePoint(di))
                {
                    skipped++;
                    continue;
                }

                foreach (var fi in di.EnumerateFiles(filter))
                {
                    try
                    {
                        if (PathSafetyGuard.IsReparsePoint(fi) || PathSafetyGuard.IsProtectedFileName(fi.Name))
                        {
                            skipped++;
                            continue;
                        }
                        if (minAgeHours > 0 && fi.LastWriteTime > cutoff)
                            continue;

                        var len = fi.Length;
                        if (dryRun)
                        {
                            totalBytes += len;
                            fileCount++;
                        }
                        else
                        {
                            fi.Delete();
                            totalBytes += len;
                            fileCount++;
                        }
                    }
                    catch
                    {
                        skipped++;
                    }
                }

                foreach (var child in di.EnumerateDirectories())
                {
                    try
                    {
                        if (PathSafetyGuard.IsReparsePoint(child))
                        {
                            skipped++;
                            continue;
                        }
                        if (PathSafetyGuard.IsInsideWsocBase(child.FullName, _logger.WorkspaceDir))
                            continue;
                        stack.Push(child.FullName);
                        subDirs.Add(child.FullName);
                    }
                    catch
                    {
                        skipped++;
                    }
                }
            }
            catch
            {
                skipped++;
            }
        }

        if (!dryRun)
        {
            for (var i = subDirs.Count - 1; i >= 0; i--)
            {
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(subDirs[i]).Any())
                        Directory.Delete(subDirs[i], recursive: false);
                }
                catch { }
            }
        }

        var mb = totalBytes / (1024d * 1024d);
        var msg = $"{label}: {mb:N2} MB ({fileCount} files, {skipped} skipped)";
        _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, moduleId, msg);
        return new CleanupTargetResult(moduleId, label, fullRoot, totalBytes, fileCount, skipped, dryRun, false, msg);
    }

    public static List<(string Label, string Dir, double MinAgeHours, string Filter)> DiscoverShaderCacheSpecs(double minAgeHours = 720)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return
        [
            ("DirectX Shader Cache (30+ days)", Path.Combine(local, "D3DSCache"), minAgeHours, "*"),
            ("NVIDIA DXCache (30+ days)", Path.Combine(local, @"NVIDIA\DXCache"), minAgeHours, "*"),
            ("NVIDIA GLCache (30+ days)", Path.Combine(local, @"NVIDIA\GLCache"), minAgeHours, "*"),
            ("NVIDIA NV_Cache (30+ days)", Path.Combine(progData, @"NVIDIA Corporation\NV_Cache"), minAgeHours, "*"),
            ("AMD DxCache (30+ days)", Path.Combine(local, @"AMD\DxCache"), minAgeHours, "*"),
            ("AMD GLCache (30+ days)", Path.Combine(local, @"AMD\GLCache"), minAgeHours, "*"),
            ("Intel ShaderCache (30+ days)", Path.Combine(local, @"Intel\ShaderCache"), minAgeHours, "*")
        ];
    }

    private (long Bytes, int Items, int Skipped) ExecuteSpecs(
        string id,
        IReadOnlyList<(string Label, string Dir, double MinAgeHours, string Filter)> specs,
        RunOptions options,
        List<string> details)
    {
        long total = 0;
        int items = 0;
        int skipped = 0;
        var matched = 0;

        foreach (var s in specs)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(s.Dir)) continue;
            matched++;
            var res = ScanDirectory(id, s.Label, s.Dir, s.MinAgeHours, s.Filter, options.DryRun);
            total += res.BytesProcessed;
            items += res.FileCount;
            skipped += res.SkippedCount;
            details.Add(res.StatusMessage);
        }

        if (matched == 0)
        {
            const string msg = "No matching cache directories present on this system.";
            _logger.Skip(id, msg);
            details.Add(msg);
        }
        return (total, items, skipped);
    }

    private CleanupTargetResult CleanSingleFileSafe(string id, string label, string filePath, bool dryRun)
    {
        if (!File.Exists(filePath))
            return new CleanupTargetResult(id, label, filePath, 0, 0, 0, dryRun, false, "");
        try
        {
            var fi = new FileInfo(filePath);
            if (PathSafetyGuard.IsReparsePoint(fi))
                return new CleanupTargetResult(id, label, filePath, 0, 0, 1, dryRun, true, $"{label}: reparse point skipped");

            var len = fi.Length;
            var mb = len / (1024d * 1024d);
            if (!dryRun) fi.Delete();
            var msg = $"{label}: {mb:N2} MB {(dryRun ? "reclaimable" : "freed")}";
            _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, id, msg);
            return new CleanupTargetResult(id, label, filePath, len, 1, 0, dryRun, false, msg);
        }
        catch
        {
            var msg = $"{label}: locked/in-use, skipped.";
            _logger.Skip(id, msg);
            return new CleanupTargetResult(id, label, filePath, 0, 0, 1, dryRun, false, msg);
        }
    }

    private static List<(string Label, string Dir, double MinAgeHours, string Filter)> DiscoverBrowserCacheSpecs()
    {
        var list = new List<(string, string, double, string)>();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        var chromiumRoots = new (string Name, string Root)[]
        {
            ("Edge", Path.Combine(local, @"Microsoft\Edge\User Data")),
            ("Chrome", Path.Combine(local, @"Google\Chrome\User Data")),
            ("Brave", Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data")),
            ("Vivaldi", Path.Combine(local, @"Vivaldi\User Data"))
        };
        var chromiumSubs = new[] { "Cache", "Code Cache", "GPUCache", "GrShaderCache", "DawnGraphiteCache", "DawnWebGPUCache", @"Crashpad\reports" };

        foreach (var (name, root) in chromiumRoots)
        {
            if (!Directory.Exists(root)) continue;
            try
            {
                foreach (var prof in Directory.GetDirectories(root))
                {
                    var pName = Path.GetFileName(prof);
                    if (pName != "Default" && !pName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) && pName != "Guest Profile")
                        continue;
                    foreach (var sub in chromiumSubs)
                    {
                        var path = Path.Combine(prof, sub);
                        if (Directory.Exists(path))
                            list.Add(($"{name} [{pName}] {sub}", path, 0, "*"));
                    }
                }
            }
            catch { }
        }

        var operaRoots = new (string Name, string Root)[]
        {
            ("Opera", Path.Combine(local, @"Opera Software\Opera Stable")),
            ("OperaGX", Path.Combine(local, @"Opera Software\Opera GX Stable")),
            ("OperaRoam", Path.Combine(roaming, @"Opera Software\Opera Stable"))
        };
        foreach (var (name, root) in operaRoots)
        {
            if (!Directory.Exists(root)) continue;
            foreach (var sub in new[] { "Cache", "Code Cache", "GPUCache" })
            {
                var path = Path.Combine(root, sub);
                if (Directory.Exists(path))
                    list.Add(($"{name} {sub}", path, 0, "*"));
            }
        }

        var ffRoot = Path.Combine(local, @"Mozilla\Firefox\Profiles");
        if (Directory.Exists(ffRoot))
        {
            try
            {
                foreach (var prof in Directory.GetDirectories(ffRoot))
                {
                    var pName = Path.GetFileName(prof);
                    foreach (var sub in new[] { "cache2", "startupCache", "jumpListCache" })
                    {
                        var path = Path.Combine(prof, sub);
                        if (Directory.Exists(path))
                            list.Add(($"Firefox [{pName}] {sub}", path, 0, "*"));
                    }
                }
            }
            catch { }
        }

        return list;
    }

    private static List<string> GetRunningBrowserNames()
    {
        var names = new[] { "msedge", "chrome", "brave", "vivaldi", "opera", "firefox" };
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in names)
        {
            try
            {
                if (Process.GetProcessesByName(n).Length > 0)
                    running.Add(n);
            }
            catch { }
        }
        return running.ToList();
    }

    private async Task<bool> StopServiceIfRunningAsync(string moduleId, string serviceName, CancellationToken ct)
    {
        try
        {
            var q = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["query", serviceName], 10_000, ct: ct).ConfigureAwait(false);
            if (q.ExitCode == 0 && q.StdOut.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
            {
                _logger.Info(moduleId, $"Temporarily stopping service {serviceName}...");
                await ProcessRunner.RunAsync(ProcessRunner.System32Tool("net.exe"), ["stop", serviceName, "/y"], 25_000, ct: ct).ConfigureAwait(false);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.Warn(moduleId, $"Could not stop {serviceName}: {ex.Message}");
        }
        return false;
    }

    private async Task RestoreServiceAsync(string moduleId, string serviceName, bool wasRunning, CancellationToken ct)
    {
        if (!wasRunning) return;
        try
        {
            _logger.Info(moduleId, $"Restoring service {serviceName}...");
            await ProcessRunner.RunAsync(ProcessRunner.System32Tool("net.exe"), ["start", serviceName], 25_000, ct: ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Warn(moduleId, $"Could not restart {serviceName}: {ex.Message}");
        }
    }

    private static async Task<string> GetServiceStatusTextAsync(string serviceName, CancellationToken ct)
    {
        try
        {
            var q = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["query", serviceName], 10_000, ct: ct).ConfigureAwait(false);
            if (q.ExitCode != 0) return "NotFound";
            if (q.StdOut.Contains("RUNNING", StringComparison.OrdinalIgnoreCase)) return "Running";
            if (q.StdOut.Contains("STOPPED", StringComparison.OrdinalIgnoreCase)) return "Stopped";
            return "Present";
        }
        catch
        {
            return "NotFound";
        }
    }

    private static void ConfigureSafeCleanmgrFlags()
    {
        string[] safe =
        [
            "Active Setup Temp Folders", "Delivery Optimization Files", "Diagnostic Data Viewer database files",
            "Downloaded Program Files", "Feedback Hub Archive log files", "Internet Cache Files",
            "Old ChkDsk Files", "RetailDemo Offline Content", "Setup Log Files",
            "System error memory dump files", "System error minidump files", "Temporary Files",
            "Temporary Setup Files", "Thumbnail Cache", "Update Cleanup", "Upgrade Discarded Files",
            "Windows Error Reporting Files", "Windows Reset Log Files", "Windows Upgrade Log Files"
        ];
        string[] deny = ["DownloadsFolder", "D3D Shader Cache", "Device Driver Packages", "User file versions"];

        using var vc = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches", writable: true);
        if (vc is null) return;
        foreach (var subName in vc.GetSubKeyNames())
        {
            try
            {
                if (safe.Contains(subName, StringComparer.OrdinalIgnoreCase))
                {
                    using var sub = vc.OpenSubKey(subName, writable: true);
                    sub?.SetValue("StateFlags0100", 2, RegistryValueKind.DWord);
                }
                else if (deny.Contains(subName, StringComparer.OrdinalIgnoreCase))
                {
                    using var sub = vc.OpenSubKey(subName, writable: true);
                    sub?.SetValue("StateFlags0100", 0, RegistryValueKind.DWord);
                }
            }
            catch { }
        }
    }

    private static int? ReadDword(string subKey, string valueName)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(subKey);
            var val = k?.GetValue(valueName);
            return val is int i ? i : null;
        }
        catch { return null; }
    }
}
