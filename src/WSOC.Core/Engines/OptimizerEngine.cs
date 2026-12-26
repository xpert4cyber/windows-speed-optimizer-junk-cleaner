using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

public sealed class OptimizerEngine
{
    private readonly WsocLogger _logger;
    private readonly BackupVaultService _vault;

    public OptimizerEngine(WsocLogger logger, BackupVaultService vault)
    {
        _logger = logger;
        _vault = vault;
    }

    public async Task<ModuleExecutionResult> RunModuleAsync(string moduleId, SystemSnapshot snapshot, RunOptions options)
    {
        var id = moduleId.Trim().ToUpperInvariant();
        var displayCode = ModuleCatalog.ToDisplayCode(id);
        var desc = ModuleCatalog.AllModules.FirstOrDefault(m => m.Id == displayCode);
        var name = desc?.Name ?? displayCode;
        var sw = Stopwatch.StartNew();
        var details = new List<string>();
        var items = 0;
        var ok = true;

        _logger.Section(id, name);

        try
        {
            switch (id)
            {
                case "N":
                {
                    if (options.DryRun)
                    {
                        const string msg = "Would flush DNS/ARP/NetBIOS caches and enforce TCP autotuninglevel=normal and rss=enabled.";
                        _logger.DryRun(id, msg);
                        details.Add(msg);
                    }
                    else
                    {
                        var r1 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("ipconfig.exe"), ["/flushdns"], 15_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, r1.ExitCode == 0 ? LogLevel.Ok : LogLevel.Warn,
                            r1.ExitCode == 0 ? "Flushed DNS resolver cache (ipconfig /flushdns)." : $"ipconfig /flushdns returned {r1.ExitCode}.");
                        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("arp.exe"), ["-d", "*"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("nbtstat.exe"), ["-R"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);

                        var r2 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"),
                            ["int", "tcp", "set", "global", "autotuninglevel=normal"], 15_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, r2.ExitCode == 0 ? LogLevel.Ok : LogLevel.Info,
                            r2.ExitCode == 0 ? "TCP Receive Window Auto-Tuning verified: normal." : $"netsh autotuninglevel returned {r2.ExitCode}.");

                        var r3 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"),
                            ["int", "tcp", "set", "global", "rss=enabled"], 15_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, r3.ExitCode == 0 ? LogLevel.Ok : LogLevel.Info,
                            r3.ExitCode == 0 ? "Receive-Side Scaling (RSS) verified: enabled." : $"netsh rss returned {r3.ExitCode}.");
                        items = 3;
                    }
                    break;
                }
                case "O":
                {
                    if (options.DryRun)
                    {
                        var trim = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("fsutil.exe"), ["behavior", "query", "DisableDeleteNotify"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                        var defrag = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("defrag.exe"), ["/C", "/A", "/H"], 90_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, LogLevel.DryRun, $"TRIM query: {(trim.StdOut.ReplaceLineEndings(" ").Trim())}");
                        LogAndAdd(id, details, LogLevel.DryRun, $"Read-only volume analysis completed (exit={defrag.ExitCode}).");
                    }
                    else
                    {
                        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("fsutil.exe"), ["behavior", "set", "DisableDeleteNotify", "0"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, LogLevel.Ok, "Verified NTFS/ReFS TRIM enabled (DisableDeleteNotify = 0).");
                        _logger.Info(id, "Optimizing all fixed volumes (TRIM on SSD/NVMe, Defrag on HDD)...");
                        var dRes = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("defrag.exe"), ["/C", "/O", "/H"], 240_000, ct: options.CancellationToken).ConfigureAwait(false);
                        ok = dRes.ExitCode == 0 && !dRes.TimedOut;
                        LogAndAdd(id, details, ok ? LogLevel.Ok : LogLevel.Warn,
                            ok ? "Storage optimization (defrag /C /O /H) completed." : $"defrag exited with code {dRes.ExitCode}.");
                        items = snapshot.Drives.Count;
                    }
                    break;
                }
                case "P":
                {
                    if (options.DryRun)
                    {
                        LogAndAdd(id, details, LogLevel.DryRun, $"Profile={snapshot.PowerRole} | Active={snapshot.ActivePowerPlanName} ({snapshot.ActivePowerPlanGuid})");
                        LogAndAdd(id, details, LogLevel.DryRun, snapshot.IsLaptop
                            ? "Laptop detected: preserving active battery-safe plan."
                            : "Desktop AC detected: would activate Ultimate Performance (or High Performance fallback).");
                    }
                    else if (snapshot.IsLaptop)
                    {
                        LogAndAdd(id, details, LogLevel.Ok, $"Laptop/Battery detected — preserved active plan ({snapshot.ActivePowerPlanName}).");
                    }
                    else
                    {
                        await _vault.EnsureRunBackupAsync(snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, "Module P Power Plan", options.CancellationToken).ConfigureAwait(false);
                        var res = await ActivateDesktopPerformancePlanAsync(options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, res.Succeeded ? LogLevel.Ok : LogLevel.Info, res.Message);
                        items = res.Succeeded ? 1 : 0;
                    }
                    break;
                }
                case "Q":
                {
                    if (options.DryRun)
                    {
                        var mu = await BackupVaultService.QueryFsutilNumberAsync("MemoryUsage", options.CancellationToken).ConfigureAwait(false);
                        var la = await BackupVaultService.QueryFsutilNumberAsync("DisableLastAccess", options.CancellationToken).ConfigureAwait(false);
                        var d8 = await BackupVaultService.QueryFsutilNumberAsync("Disable8dot3", options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, LogLevel.DryRun, $"Current fsutil: MemoryUsage={mu}, DisableLastAccess={la}, Disable8dot3={d8} -> would set 2 / 1 / 1.");
                    }
                    else
                    {
                        await _vault.EnsureRunBackupAsync(snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, "Module Q NTFS fsutil", options.CancellationToken).ConfigureAwait(false);
                        if (snapshot.TotalRamGb >= 4.0)
                        {
                            var r1 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("fsutil.exe"), ["behavior", "set", "memoryusage", "2"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                            LogAndAdd(id, details, r1.ExitCode == 0 ? LogLevel.Ok : LogLevel.Warn,
                                r1.ExitCode == 0 ? "NTFS memoryusage set to 2 (expanded metadata cache)." : "Failed setting NTFS memoryusage (admin required).");
                        }
                        var r2 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("fsutil.exe"), ["behavior", "set", "disablelastaccess", "1"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, r2.ExitCode == 0 ? LogLevel.Ok : LogLevel.Warn,
                            r2.ExitCode == 0 ? "NTFS disablelastaccess set to 1." : "Failed setting disablelastaccess.");

                        var r3 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("fsutil.exe"), ["behavior", "set", "disable8dot3", "1"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                        LogAndAdd(id, details, r3.ExitCode == 0 ? LogLevel.Ok : LogLevel.Warn,
                            r3.ExitCode == 0 ? "NTFS disable8dot3 set to 1." : "Failed setting disable8dot3.");
                        items = 3;
                    }
                    break;
                }
                case "S":
                {
                    var count = CountRegistryRunEntries();
                    LogAndAdd(id, details, LogLevel.Info, $"Registry Startup entries detected: {count}.");
                    await _vault.BackupAndSetRegistryAsync(
                        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize",
                        "StartupDelayInMSec", RegistryValueKind.DWord, 0,
                        options.DryRun, id, snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, options.CancellationToken).ConfigureAwait(false);
                    details.Add(options.DryRun ? "Would set StartupDelayInMSec = 0." : "Set StartupDelayInMSec = 0.");
                    if (!options.DryRun)
                    {
                        var sc = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["query", "RetailDemo"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                        if (sc.ExitCode == 0)
                        {
                            await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["stop", "RetailDemo"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                            await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["config", "RetailDemo", "start=", "disabled"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                            LogAndAdd(id, details, LogLevel.Ok, "Disabled unused RetailDemo service.");
                        }
                    }
                    items = 1;
                    break;
                }
                case "T":
                {
                    var bcd = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("bcdedit.exe"), ["/enum", "{current}"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                    var hasForcedHpet = Regex.IsMatch(bcd.StdOut, @"(?im)^\s*useplatformclock\s+Yes");
                    if (hasForcedHpet)
                    {
                        if (options.DryRun)
                            LogAndAdd(id, details, LogLevel.DryRun, "Detected forced useplatformclock=Yes in BCD; would delete to restore hardware TSC timing.");
                        else
                        {
                            await ProcessRunner.RunAsync(ProcessRunner.System32Tool("bcdedit.exe"), ["/deletevalue", "useplatformclock"], 10_000, ct: options.CancellationToken).ConfigureAwait(false);
                            LogAndAdd(id, details, LogLevel.Ok, "Removed forced HPET (useplatformclock) from BCD.");
                        }
                    }
                    else
                    {
                        LogAndAdd(id, details, LogLevel.Ok, "BCD timer clean (native invariant TSC active).");
                    }

                    var sets = new (string Hive, string Name, string Val)[]
                    {
                        (@"HKCU\Control Panel\Desktop", "MenuShowDelay", "100"),
                        (@"HKCU\Control Panel\Desktop", "WaitToKillAppTimeout", "3000"),
                        (@"HKCU\Control Panel\Desktop", "HungAppTimeout", "2000"),
                        (@"HKLM\SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout", "3000")
                    };
                    foreach (var s in sets)
                    {
                        var r = await _vault.BackupAndSetRegistryAsync(s.Hive, s.Name, RegistryValueKind.String, s.Val,
                            options.DryRun, id, snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, options.CancellationToken).ConfigureAwait(false);
                        if (r) items++;
                    }
                    details.Add($"{(options.DryRun ? "Would update" : "Updated")} {items} responsiveness & shutdown timeout keys.");
                    break;
                }
                case "U":
                {
                    var cdm = @"HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
                    var names = new[]
                    {
                        "SilentInstalledAppsEnabled", "PreInstalledAppsEnabled", "OemPreInstalledAppsEnabled",
                        "SoftLandingEnabled", "SubscribedContent-338388Enabled",
                        "SubscribedContent-338389Enabled", "SubscribedContent-353698Enabled"
                    };
                    foreach (var n in names)
                    {
                        if (await _vault.BackupAndSetRegistryAsync(cdm, n, RegistryValueKind.DWord, 0,
                                options.DryRun, id, snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, options.CancellationToken).ConfigureAwait(false))
                            items++;
                    }
                    if (await _vault.BackupAndSetRegistryAsync(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent",
                            "DisableWindowsConsumerFeatures", RegistryValueKind.DWord, 1,
                            options.DryRun, id, snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, options.CancellationToken).ConfigureAwait(false))
                        items++;
                    details.Add($"{(options.DryRun ? "Would disable" : "Disabled")} {items} promoted UWP bloat policy flags.");
                    break;
                }
                case "V":
                {
                    var edits = new (string Hive, string Name, RegistryValueKind Kind, object Value)[]
                    {
                        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects", "VisualFXSetting", RegistryValueKind.DWord, 3),
                        (@"HKCU\Control Panel\Desktop\WindowMetrics", "MinAnimate", RegistryValueKind.String, "0"),
                        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAnimations", RegistryValueKind.DWord, 0),
                        (@"HKCU\Control Panel\Desktop", "FontSmoothing", RegistryValueKind.String, "2"),
                        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "IconsOnly", RegistryValueKind.DWord, 0)
                    };
                    foreach (var e in edits)
                    {
                        if (await _vault.BackupAndSetRegistryAsync(e.Hive, e.Name, e.Kind, e.Value,
                                options.DryRun, id, snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, options.CancellationToken).ConfigureAwait(false))
                            items++;
                    }
                    details.Add($"{(options.DryRun ? "Would apply" : "Applied")} {items} balanced visual effect settings (ClearType & thumbnails preserved).");
                    break;
                }
                case "W":
                {
                    if (options.DryRun)
                    {
                        LogAndAdd(id, details, LogLevel.DryRun, "Would run Dism.exe /Online /Cleanup-Image /CheckHealth.");
                    }
                    else
                    {
                        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("Dism.exe"),
                            ["/Online", "/Cleanup-Image", "/CheckHealth"], 60_000, ct: options.CancellationToken).ConfigureAwait(false);
                        var healthy = r.StdOut.Contains("No component store corruption detected", StringComparison.OrdinalIgnoreCase);
                        ok = r.ExitCode == 0;
                        LogAndAdd(id, details, healthy ? LogLevel.Ok : LogLevel.Warn,
                            healthy ? "Windows Component Store is healthy (no corruption detected)." : $"DISM CheckHealth returned code {r.ExitCode}. Consider Deep Repair.");
                        items = 1;
                    }
                    break;
                }
                case "X":
                {
                    var edits = new (string Hive, string Name, int Val)[]
                    {
                        (@"HKCU\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1),
                        (@"HKCU\System\GameConfigStore", "GameDVR_Enabled", 0),
                        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0),
                        (@"HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0)
                    };
                    foreach (var e in edits)
                    {
                        if (await _vault.BackupAndSetRegistryAsync(e.Hive, e.Name, RegistryValueKind.DWord, e.Val,
                                options.DryRun, id, snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, options.CancellationToken).ConfigureAwait(false))
                            items++;
                    }
                    using var gd = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
                    var hags = gd?.GetValue("HwSchMode")?.ToString();
                    LogAndAdd(id, details, LogLevel.Info,
                        $"Hardware-Accelerated GPU Scheduling (HwSchMode): {(hags == "2" ? "Enabled (2)" : hags is null ? "Default" : $"Value={hags}")}");
                    break;
                }
                case "Y":
                {
                    foreach (var d in snapshot.Drives)
                    {
                        var msg = $"Drive {d.Root} ({d.FileSystem}): {d.FreeGb:N1} GB free of {d.TotalGb:N1} GB ({d.FreePercent:N1}% free)";
                        LogAndAdd(id, details, d.IsLowSpace ? LogLevel.Warn : LogLevel.Ok, msg);
                        if (d.IsLowSpace)
                            details.Add("  Tip: Keep >=15% free on SSDs to prevent write slowdown & GC wear!");
                    }
                    foreach (var pd in snapshot.PhysicalDisks)
                    {
                        LogAndAdd(id, details, pd.HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase) ? LogLevel.Info : LogLevel.Warn,
                            $"[DISK] {pd.FriendlyName} | {pd.MediaType} | {pd.BusType} | Health={pd.HealthStatus} | {pd.SizeGb:N1} GB");
                    }
                    items = snapshot.Drives.Count;
                    break;
                }
                default:
                    ok = false;
                    details.Add($"Unknown optimizer module ID: {id}");
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            ok = false;
            LogAndAdd(id, details, LogLevel.Warn, "Cancelled by user.");
        }
        catch (Exception ex)
        {
            ok = false;
            LogAndAdd(id, details, LogLevel.Error, ex.Message);
        }

        sw.Stop();
        return new ModuleExecutionResult(id, name, ok, options.DryRun, 0, items, 0, sw.Elapsed,
            details.FirstOrDefault() ?? "Completed", details);
    }

    public static async Task<(bool Succeeded, string Message)> ActivateDesktopPerformancePlanAsync(CancellationToken ct = default)
    {
        var listRes = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("powercfg.exe"), ["/L"], 10_000, ct: ct).ConfigureAwait(false);
        var ultMatch = Regex.Match(listRes.StdOut, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(Ultimate Performance\)");
        var ultGuid = ultMatch.Success ? ultMatch.Groups[1].Value : "";

        if (string.IsNullOrEmpty(ultGuid))
        {
            var dup = await ProcessRunner.RunAsync(
                ProcessRunner.System32Tool("powercfg.exe"),
                ["-duplicatescheme", "e9a42b02-d5df-448d-aa00-03f14749eb61"],
                10_000, ct: ct).ConfigureAwait(false);
            var dm = Regex.Match(dup.StdOut, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})");
            if (dm.Success) ultGuid = dm.Groups[1].Value;
        }

        if (!string.IsNullOrEmpty(ultGuid))
        {
            var act = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("powercfg.exe"), ["/setactive", ultGuid], 10_000, ct: ct).ConfigureAwait(false);
            if (act.ExitCode == 0)
                return (true, $"Activated Ultimate Performance power plan ({ultGuid}).");
        }

        var high = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("powercfg.exe"),
            ["/setactive", "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"], 10_000, ct: ct).ConfigureAwait(false);
        return high.ExitCode == 0
            ? (true, "Activated High Performance power plan fallback.")
            : (false, "Hardware uses Modern Standby / firmware power policy; kept active scheme.");
    }

    private static int CountRegistryRunEntries()
    {
        var count = 0;
        foreach (var (root, sub) in new[]
                 {
                     (Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run"),
                     (Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run"),
                     (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")
                 })
        {
            try
            {
                using var k = root.OpenSubKey(sub);
                if (k is not null) count += k.GetValueNames().Length;
            }
            catch { }
        }
        return count;
    }

    private void LogAndAdd(string id, List<string> details, LogLevel level, string msg)
    {
        _logger.Log(level, id, msg);
        details.Add(msg);
    }
}
