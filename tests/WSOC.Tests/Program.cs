using System.Diagnostics;
using Microsoft.Win32;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;
using Wsoc.Core.Telemetry;

var passed = 0;
var failed = 0;

void Assert(bool cond, string name)
{
    if (cond)
    {
        Console.WriteLine($"  [PASS] {name}");
        passed++;
    }
    else
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine($"  [FAIL] {name}");
        Console.ResetColor();
        failed++;
    }
}

Console.WriteLine("============================================================");
Console.WriteLine("  WSOC v3.0 Enterprise — Automated Safety & Engine Tests");
Console.WriteLine("============================================================");

// 1. ModuleCatalog completeness (Junk Cleaner + Performance Engine)
{
    var ids = ModuleCatalog.AllModules.Select(m => m.Id).ToList();
    Assert(ids.Count == 26 && ids.Distinct().Count() == 26, "ModuleCatalog contains all 26 unique executive modules");
    Assert(ModuleCatalog.CleanerModules.Count == 13 && ModuleCatalog.CleanerModules.All(m => m.Id.StartsWith("CLN-")), "CleanerModules count == 13 (CLN-01..CLN-13)");
    Assert(ModuleCatalog.OptimizerModules.Count == 13 && ModuleCatalog.OptimizerModules.All(m => m.Id.StartsWith("OPT-")), "OptimizerModules count == 13 (OPT-01..OPT-13)");
    Assert(ModuleCatalog.ToEngineKey("CLN-01") == "A" && ModuleCatalog.ToDisplayCode("A") == "CLN-01", "ModuleCatalog maps CLN-01 <-> engine key cleanly");
    Assert(ModuleCatalog.ToEngineKey("OPT-13") == "Z" && ModuleCatalog.ToDisplayCode("Z") == "OPT-13", "ModuleCatalog maps OPT-13 <-> engine key cleanly");
    Assert(ModuleCatalog.AllModules.All(m => !string.IsNullOrWhiteSpace(m.Summary) && !string.IsNullOrWhiteSpace(m.SafetyGuard)),
        "All 26 modules have Summary and SafetyGuard");
}

// 2. PathSafetyGuard
{
    var fakeWsocBase = Path.Combine(Path.GetTempPath(), "wsoc_test_base_" + Guid.NewGuid().ToString("N"));
    Assert(PathSafetyGuard.IsProtectedRoot(@"C:\"), "Blocks C:\\ root");
    Assert(PathSafetyGuard.IsProtectedRoot(@"D:\"), "Blocks D:\\ root");
    Assert(PathSafetyGuard.IsProtectedRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)), "Blocks Windows directory");
    Assert(PathSafetyGuard.IsProtectedRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32")), "Blocks System32");
    Assert(PathSafetyGuard.IsProtectedRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "WinSxS")), "Blocks WinSxS");
    Assert(PathSafetyGuard.IsProtectedRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")), "Blocks Downloads");
    Assert(PathSafetyGuard.IsProtectedRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents")), "Blocks Documents");
    Assert(PathSafetyGuard.IsProtectedRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop")), "Blocks Desktop");
    Assert(PathSafetyGuard.IsProtectedRoot(fakeWsocBase, fakeWsocBase), "Blocks WSOC own workspace dir");
    Assert(PathSafetyGuard.IsProtectedFileName("container.dat"), "Protects container.dat");
    Assert(PathSafetyGuard.IsProtectedFileName("layout.ini"), "Protects layout.ini");
    Assert(!PathSafetyGuard.IsProtectedRoot(Path.Combine(Path.GetTempPath(), "safe_wsoc_sandbox")), "Allows safe temp sandbox dir");
}

// 3. CleanupEngine Dry-Run, Age Filter, Protected Filenames, ACL Root Preservation & Junction Exclusion
{
    var sandbox = Path.Combine(Path.GetTempPath(), "WSOC_Test_" + Guid.NewGuid().ToString("N"));
    var loggerDir = Path.Combine(Path.GetTempPath(), "WSOC_TestLog_" + Guid.NewGuid().ToString("N"));
    var outsideTarget = Path.Combine(Path.GetTempPath(), "WSOC_Outside_" + Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(sandbox);
        Directory.CreateDirectory(outsideTarget);
        var outsideFile = Path.Combine(outsideTarget, "must_survive.txt");
        File.WriteAllText(outsideFile, "precious data");

        var oldFile = Path.Combine(sandbox, "old_junk.tmp");
        File.WriteAllText(oldFile, new string('A', 4096));
        File.SetLastWriteTime(oldFile, DateTime.Now.AddHours(-5));

        var freshFile = Path.Combine(sandbox, "fresh.tmp");
        File.WriteAllText(freshFile, new string('B', 2048));
        File.SetLastWriteTime(freshFile, DateTime.Now);

        var protFile = Path.Combine(sandbox, "container.dat");
        File.WriteAllText(protFile, "keep");
        File.SetLastWriteTime(protFile, DateTime.Now.AddHours(-10));

        // Create NTFS junction pointing to outsideTarget
        var junctionPath = Path.Combine(sandbox, "evil_junction");
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{outsideTarget}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using (var p = Process.Start(psi)) p?.WaitForExit(5000);

        var logger = new WsocLogger(loggerDir);
        var engine = new CleanupEngine(logger);

        var dry = engine.ScanDirectory("TEST", "Sandbox", sandbox, minAgeHours: 1, filter: "*", dryRun: true);
        Assert(dry.FileCount == 1 && dry.BytesProcessed == 4096, "Dry-run counts only 1 old non-protected file (4096 bytes)");
        Assert(File.Exists(oldFile), "Dry-run never deletes old file");
        Assert(File.Exists(outsideFile), "Dry-run never traverses junction");

        var live = engine.ScanDirectory("TEST", "Sandbox", sandbox, minAgeHours: 1, filter: "*", dryRun: false);
        Assert(live.FileCount == 1 && !File.Exists(oldFile), "Live clean deletes old file");
        Assert(File.Exists(freshFile), "Live clean keeps fresh (<1h) file");
        Assert(File.Exists(protFile), "Live clean keeps container.dat");
        Assert(Directory.Exists(sandbox), "Live clean preserves root folder (ACL-safe)");
        Assert(File.Exists(outsideFile), "Live clean NEVER traverses NTFS junction to outside target");
    }
    finally
    {
        try { var j = Path.Combine(sandbox, "evil_junction"); if (Directory.Exists(j)) Directory.Delete(j, false); } catch { }
        try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        try { if (Directory.Exists(outsideTarget)) Directory.Delete(outsideTarget, true); } catch { }
        try { if (Directory.Exists(loggerDir)) Directory.Delete(loggerDir, true); } catch { }
    }
}

// 4. BackupVaultService round-trip in isolated HKCU test key
{
    var testKeySub = @"Software\WSOC_UnitTest_" + Guid.NewGuid().ToString("N")[..8];
    var hivePath = @"HKCU\" + testKeySub;
    var loggerDir = Path.Combine(Path.GetTempPath(), "WSOC_VaultLog_" + Guid.NewGuid().ToString("N"));
    try
    {
        using (var k = Registry.CurrentUser.CreateSubKey(testKeySub))
            k.SetValue("ExistingVal", 42, RegistryValueKind.DWord);

        var logger = new WsocLogger(loggerDir);
        var vault = new BackupVaultService(logger);

        await vault.BackupAndSetRegistryAsync(hivePath, "ExistingVal", RegistryValueKind.DWord, 99, false, "TEST");
        await vault.BackupAndSetRegistryAsync(hivePath, "NewVal", RegistryValueKind.String, "hello", false, "TEST");

        using (var k = Registry.CurrentUser.OpenSubKey(testKeySub))
        {
            Assert(Equals(k?.GetValue("ExistingVal"), 99), "BackupAndSet updated ExistingVal to 99");
            Assert(Equals(k?.GetValue("NewVal"), "hello"), "BackupAndSet created NewVal='hello'");
        }

        var bkpDir = vault.ActiveRunDirectory!;
        await vault.RestoreBackupAsync(bkpDir, dryRun: true);
        using (var k = Registry.CurrentUser.OpenSubKey(testKeySub))
            Assert(Equals(k?.GetValue("ExistingVal"), 99), "Restore dry-run does not modify registry");

        await vault.RestoreBackupAsync(bkpDir, dryRun: false);
        using (var k = Registry.CurrentUser.OpenSubKey(testKeySub))
        {
            Assert(Equals(k?.GetValue("ExistingVal"), 42), "Restore reverted ExistingVal back to 42");
            Assert(k?.GetValue("NewVal") is null, "Restore removed WSOC-created NewVal");
        }
    }
    finally
    {
        try { Registry.CurrentUser.DeleteSubKeyTree(testKeySub, throwOnMissingSubKey: false); } catch { }
        try { if (Directory.Exists(loggerDir)) Directory.Delete(loggerDir, true); } catch { }
    }
}

// 5. GamingEngine.MergeDirectXSetting
{
    var m1 = GamingEngine.MergeDirectXSetting("", "SwapEffectUpgradeEnable", "1");
    Assert(m1.Contains("SwapEffectUpgradeEnable=1;"), "MergeDirectXSetting creates new setting");
    var m2 = GamingEngine.MergeDirectXSetting("AutoHDREnable=1;SwapEffectUpgradeEnable=0;", "SwapEffectUpgradeEnable", "1");
    Assert(m2.Contains("AutoHDREnable=1") && m2.Contains("SwapEffectUpgradeEnable=1") && !m2.Contains("SwapEffectUpgradeEnable=0"),
        "MergeDirectXSetting updates target while preserving unrelated DirectX flags");
}

// 6. StartupManagerService helpers
{
    Assert(StartupManagerService.ExtractExecutablePath("\"C:\\Program Files\\App\\app.exe\" --tray") == @"C:\Program Files\App\app.exe",
        "ExtractExecutablePath handles quoted path with args");
    Assert(StartupManagerService.IsSuspiciousStartupPath(@"C:\Users\me\AppData\Local\Temp\evil.exe", ""),
        "Flags Temp startup path as suspicious");
    Assert(!StartupManagerService.IsSuspiciousStartupPath(@"C:\Program Files\Vendor\app.exe", ""),
        "Does not flag Program Files startup path");
}

// 7. SystemDetector & ScoringEngine & ReportExporter
{
    var loggerDir = Path.Combine(Path.GetTempPath(), "WSOC_RepLog_" + Guid.NewGuid().ToString("N"));
    try
    {
        var det = new SystemDetector();
        var snap = await det.CaptureSnapshotAsync(loggerDir);
        Assert(!string.IsNullOrWhiteSpace(snap.OsName) && snap.TotalRamGb > 0 && snap.Drives.Count > 0,
            $"SystemDetector captured OS ({snap.OsName}), RAM ({snap.TotalRamGb} GB), Drives ({snap.Drives.Count})");

        var displays = GamingEngine.DetectDisplays();
        Assert(displays is not null, $"GamingEngine.DetectDisplays executed cleanly ({displays?.Count ?? 0} displays)");

        var scores = ScoringEngine.Compute(snap, 250 * 1024 * 1024);
        Assert(scores.OverallScore is >= 0 and <= 100 && !string.IsNullOrEmpty(scores.Grade),
            $"ScoringEngine returned bounded score {scores.OverallScore}/100 ({scores.Grade})");

        var rep = new WsocEnterpriseReport("TEST-1", WsocOrchestrator.Version, DateTime.Now, snap, scores,
            null, null, null, null, null, null, null, []);
        var htmlOut = Path.Combine(loggerDir, "r.html");
        var jsonOut = Path.Combine(loggerDir, "r.json");
        var csvOut = Path.Combine(loggerDir, "r.csv");
        var (_, hSha) = await ReportExporter.ExportHtmlAsync(rep, htmlOut);
        var (_, jSha) = await ReportExporter.ExportJsonAsync(rep, jsonOut);
        var (_, cSha) = await ReportExporter.ExportCsvAsync(rep, csvOut);
        Assert(hSha.Length == 64 && File.Exists(htmlOut), "HTML report exported with SHA-256");
        Assert(jSha.Length == 64 && File.Exists(jsonOut), "JSON report exported with SHA-256");
        Assert(cSha.Length == 64 && File.Exists(csvOut), "CSV report exported with SHA-256");

        // 8. Lynis-style Hardening Plan & Bottleneck Detector
        var orch = new WsocOrchestrator(loggerDir);
        var plan = orch.Hardening.BuildSafeHardeningPlan([]);
        Assert(plan.Count >= 10 && plan.All(p => !string.IsNullOrWhiteSpace(p.BenchmarkRef) && !string.IsNullOrWhiteSpace(p.RollbackNote)),
            $"WindowsHardeningEngine returned {plan.Count} reversible hardening actions with compliance refs");

        var dummyLogs = new LogsScanSummary([], [], 5, 4, 1, 45, 2, 120, DateTime.Now);
        var dummyGame = new GamingAssessment(70, true, false, false, false, false, true, true, true, true, snap.OsBuild, [], [], [], [], [], DateTime.Now);
        var dummyDrv = new DriverAuditResult([], [], [], [], false, "", DateTime.Now);
        var dummySec = new SecurityAuditResult(75, "B", [new("WIN-NET-001", "Network", "LLMNR", CheckStatus.Warn, "On", "Off", "CIS", "", "", null)], [], [], [], DateTime.Now);
        var dummyNet = new NetworkOverview([], "normal", "enabled", "Wi-Fi", true, DateTime.Now);
        var bns = WsocOrchestrator.DetectBottlenecks(snap, 500L * 1024 * 1024, dummyGame, dummyDrv, dummySec, dummyLogs, dummyNet);
        Assert(bns.Any(b => b.Id == "BN-JUNK") && bns.Any(b => b.Id == "BN-EVTLOG") && bns.Any(b => b.Id == "BN-DVR"),
            $"DetectBottlenecks flagged junk, oversized event logs & GameDVR ({bns.Count} bottlenecks)");

        // 9. Estimated Time, Progress & ETA Helpers
        Assert(ModuleCatalog.AllModules.All(m => m.EstimatedSeconds > 0), "All 26 modules define EstimatedSeconds > 0");
        Assert(ModuleCatalog.EstimateSeconds(["CLN-01", "CLN-13"], dryRun: false) > ModuleCatalog.EstimateSeconds(["CLN-01", "CLN-13"], dryRun: true),
            "ModuleCatalog.EstimateSeconds scales live vs dry-run accurately");
        Assert(TimeEstimateHelper.FormatDuration(TimeSpan.FromSeconds(125)) == "02:05", "TimeEstimateHelper.FormatDuration formats mm:ss");
        Assert(TimeEstimateHelper.FormatCompactEstimate(45) == "~45s" && TimeEstimateHelper.FormatCompactEstimate(120) == "~2m",
            "TimeEstimateHelper.FormatCompactEstimate formats seconds & minutes");
        var eta = TimeEstimateHelper.ComputeEtaRemaining(TimeSpan.FromSeconds(10), 40, 25);
        Assert(eta.HasValue && eta.Value.TotalSeconds is >= 25 and <= 35, $"TimeEstimateHelper.ComputeEtaRemaining returned ~{eta?.TotalSeconds:N0}s");

        // 10. WindowsLogsService Safety Guards, Bulk Dry-Run & Enabled-State Backup Round-Trip
        Assert(WindowsLogsService.IsCriticalCoreLog("Security") &&
               WindowsLogsService.IsCriticalCoreLog("System") &&
               WindowsLogsService.IsCriticalCoreLog("Application") &&
               WindowsLogsService.IsCriticalCoreLog("Microsoft-Windows-Windows Defender/Operational") &&
               WindowsLogsService.IsCriticalCoreLog("Microsoft-Windows-PowerShell/Operational") &&
               WindowsLogsService.IsCriticalCoreLog("Microsoft-Windows-Sysmon/Operational"),
            "WindowsLogsService protects all critical OS & SOC audit logs (incl. Sysmon)");
        Assert(!WindowsLogsService.IsCriticalCoreLog("VendorApp/Operational"), "Non-critical app log is NOT marked protected");
        Assert(WindowsLogsService.IsDiskLogOlderThanSafetyWindow(DateTime.Now.AddHours(-2), 1.0) &&
               !WindowsLogsService.IsDiskLogOlderThanSafetyWindow(DateTime.Now.AddMinutes(-10), 1.0),
            "Disk log 1-hour safety guard distinguishes stale vs fresh logs");

        var sampleLogs = new List<WindowsEventLogInfo>
        {
            new("Security", "Administrative", true, 5000, 20.0, 20.0, "Circular", true, "Core Windows"),
            new("System", "Administrative", true, 2000, 12.0, 20.0, "Circular", true, "Core Windows"),
            new("VendorApp/Operational", "Operational", true, 400, 5.5, 16.0, "Circular", false, "Third-Party / Custom"),
            new("EmptyLog/Debug", "Debug", false, 0, 0.0, 1.0, "Circular", false, "Windows Subsystem")
        };
        var cleanDry = await orch.LogsManager.CleanAllLogsAsync(sampleLogs, includeOnlyPopulated: true, includeProtectedNonSecurity: false, dryRun: true);
        Assert(cleanDry.SucceededCount == 1 && cleanDry.SkippedProtectedCount == 2 && cleanDry.SkippedAlreadyStateCount == 1 && cleanDry.FreedMb == 5.5,
            "CleanAllLogsAsync dry-run protects core logs, skips empty logs & counts eligible log MB");

        var disDry = await orch.LogsManager.SetBatchEventLogsEnabledAsync(sampleLogs, enable: false, skipCriticalWhenDisabling: true, saveBackupBeforeDisable: false, dryRun: true);
        Assert(disDry.SucceededCount == 1 && disDry.SkippedProtectedCount == 2 && disDry.SkippedAlreadyStateCount == 1,
            "SetBatchEventLogsEnabledAsync dry-run protects critical logs & disables only non-core enabled");

        var classicSample = new List<WindowsEventLogInfo>
        {
            new("OAlerts", "Administrative", true, 12, 0.1, 1.0, "Circular", false, "Third-Party / Custom", IsClassicLog: true),
            new("VendorApp/Operational", "Operational", true, 10, 0.5, 4.0, "Circular", false, "Third-Party / Custom", IsClassicLog: false)
        };
        var clsDry = await orch.LogsManager.SetBatchEventLogsEnabledAsync(classicSample, enable: false, skipCriticalWhenDisabling: true, saveBackupBeforeDisable: false, dryRun: true);
        Assert(clsDry.SucceededCount == 1 && clsDry.SkippedClassicCount == 1,
            "SetBatchEventLogsEnabledAsync skips Windows Classic (clear-only) logs accurately");

        var bkpPath = await orch.LogsManager.BackupEnabledLogStatesAsync(sampleLogs, "unit-test");
        Assert(!string.IsNullOrEmpty(bkpPath) && File.Exists(bkpPath), "BackupEnabledLogStatesAsync creates JSON rollback snapshot");
        var restDry = await orch.LogsManager.RestoreEnabledLogStatesAsync(bkpPath, dryRun: true);
        Assert(restDry.SucceededCount == 1, "RestoreEnabledLogStatesAsync dry-run restores saved non-core log list");

        // Fresh disk log safety check
        var freshDiskLog = Path.Combine(loggerDir, "active_fresh.log");
        File.WriteAllText(freshDiskLog, new string('X', 8192));
        var diskGuardRes = orch.LogsManager.CleanSelectedDiskLogs(
            [new DiskLogFileInfo("active_fresh.log", "TestApp", freshDiskLog, 0.01, DateTime.Now, true)], dryRun: false);
        Assert(diskGuardRes.DeletedCount == 0 && diskGuardRes.SkippedCount == 1 && File.Exists(freshDiskLog),
            "CleanSelectedDiskLogs refuses fresh (<1h old) log file even if flagged safe");

        // 11. Startup & Driver Safety Guards
        Assert(StartupManagerService.IsProtectedStartupEntry(new StartupEntryInfo("1", "SecurityHealth", @"C:\Windows\System32\SecurityHealthSystray.exe", @"C:\Windows\System32\SecurityHealthSystray.exe", @"HKLM\...\Run", "Machine", true, "Valid", "Microsoft Windows", false)),
            "StartupManagerService protects signed Microsoft/SecurityHealth entry");
        Assert(!StartupManagerService.IsProtectedStartupEntry(new StartupEntryInfo("2", "RandomUpdater", @"C:\Program Files\Foo\upd.exe", @"C:\Program Files\Foo\upd.exe", @"HKCU\...\Run", "User", true, "Unsigned", "", false)),
            "StartupManagerService allows selecting unsigned third-party updater");

        var badDrvExport = await orch.Drivers.ExportDriverBackupAsync(@"C:\");
        Assert(!badDrvExport.Succeeded, "DriverCenterService refuses exporting directly into C:\\ root");
        var badWinget = await orch.Drivers.InstallWingetPackageAsync("foo & calc.exe");
        Assert(!badWinget.Succeeded, "DriverCenterService rejects invalid WinGet package ID characters");

        // 12. DeepDriveScannerService (No Depth Cap, Installed-App Logs, Cloud/Junction/Personal Safety)
        Assert(DeepDriveScannerService.IsReparseOrCloudPlaceholder(FileAttributes.ReparsePoint) &&
               DeepDriveScannerService.IsReparseOrCloudPlaceholder(FileAttributes.Offline) &&
               DeepDriveScannerService.IsReparseOrCloudPlaceholder((FileAttributes)0x00400000),
            "DeepDriveScannerService skips ReparsePoint, Offline & Cloud RecallOnDataAccess placeholders");

        var dsSandbox = Path.Combine(Path.GetTempPath(), "WSOC_DeepScan_" + Guid.NewGuid().ToString("N"));
        var dsOutside = Path.Combine(Path.GetTempPath(), "WSOC_DeepOut_" + Guid.NewGuid().ToString("N"));
        try
        {
            var deepAppLogs = Path.Combine(dsSandbox, "A", "B", "C", "MyApp", "Logs");
            var defDir = Path.Combine(dsSandbox, "Microsoft", "Windows Defender");
            var dlDir = Path.Combine(dsSandbox, "Downloads");
            Directory.CreateDirectory(deepAppLogs);
            Directory.CreateDirectory(defDir);
            Directory.CreateDirectory(dlDir);
            Directory.CreateDirectory(dsOutside);

            var fDepth5Log = Path.Combine(deepAppLogs, "service.log");
            var fRotatedLog = Path.Combine(deepAppLogs, "app.log.1");
            var fTxtLog = Path.Combine(deepAppLogs, "debug_output.txt");
            var fEvtx = Path.Combine(deepAppLogs, "System.evtx");
            var fDmp = Path.Combine(dsSandbox, "crash.dmp");
            var fStaleTmp = Path.Combine(dsSandbox, "stale.tmp");
            var fFreshTmp = Path.Combine(dsSandbox, "fresh.tmp");
            var fDefLog = Path.Combine(defDir, "scan.log");
            var fDlTmp = Path.Combine(dlDir, "user.tmp");
            var fOutLog = Path.Combine(dsOutside, "outside.log");

            foreach (var p in new[] { fDepth5Log, fRotatedLog, fTxtLog, fEvtx, fDmp, fStaleTmp, fDefLog, fDlTmp, fOutLog })
            {
                File.WriteAllText(p, new string('Z', 4096));
                File.SetLastWriteTime(p, DateTime.Now.AddDays(-2));
            }
            File.WriteAllText(fFreshTmp, new string('F', 4096));
            File.SetLastWriteTime(fFreshTmp, DateTime.Now);

            var jPath = Path.Combine(dsSandbox, "escape_junction");
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{jPath}\" \"{dsOutside}\"") { UseShellExecute = false, CreateNoWindow = true }))
                p?.WaitForExit(5000);

            var dsRes = await orch.DeepScanner.ScanAllDrivesAsync([dsSandbox]);
            Assert(dsRes.AllAppAndOsLogs.Any(l => l.FullPath == fDepth5Log), "DeepScanner finds nested log beyond depth 2 (zero depth cap)");
            Assert(dsRes.AllAppAndOsLogs.Any(l => l.FullPath == fRotatedLog), "DeepScanner finds rotated .log.1 file");
            Assert(dsRes.AllAppAndOsLogs.Any(l => l.FullPath == fTxtLog), "DeepScanner finds debug_output.txt inside Logs folder");
            Assert(dsRes.AllAppAndOsLogs.Any(l => l.FullPath == fEvtx && !l.IsSafeToClean), "DeepScanner inventories .evtx as protected (never safe-delete)");
            Assert(dsRes.AllAppAndOsLogs.Any(l => l.FullPath == fDefLog && !l.IsSafeToClean), "DeepScanner protects Windows Defender logs");
            Assert(!dsRes.AllAppAndOsLogs.Any(l => l.FullPath == fOutLog), "DeepScanner NEVER traverses NTFS junction");
            Assert(!dsRes.JunkCandidates.Any(j => j.FullPath == fDlTmp), "DeepScanner NEVER flags Downloads personal files as junk");
            Assert(dsRes.JunkCandidates.Any(j => j.FullPath == fDmp && j.IsSafeToClean) &&
                   dsRes.JunkCandidates.Any(j => j.FullPath == fStaleTmp && j.IsSafeToClean) &&
                   !dsRes.JunkCandidates.Any(j => j.FullPath == fFreshTmp),
                "DeepScanner flags stale >24h .dmp/.tmp as SAFE and ignores fresh <1h .tmp");

            var dryJunk = orch.DeepScanner.CleanSelectedJunk(dsRes.JunkCandidates, dryRun: true);
            Assert(dryJunk.DeletedCount == 2 && File.Exists(fDmp) && File.Exists(fStaleTmp), "DeepScanner dry-run counts safe junk without deleting");

            var liveJunk = orch.DeepScanner.CleanSelectedJunk(dsRes.JunkCandidates, dryRun: false);
            Assert(liveJunk.DeletedCount == 2 && !File.Exists(fDmp) && !File.Exists(fStaleTmp) && File.Exists(fDlTmp),
                "DeepScanner live clean deletes only safe junk & protects Downloads");

            var dsCsv = Path.Combine(dsSandbox, "deep.csv");
            await DeepDriveScannerService.ExportDeepScanCsvAsync(dsRes, dsCsv);
            Assert(File.Exists(dsCsv) && File.ReadAllText(dsCsv).Contains("service.log"), "DeepScanner exports full CSV inventory");
        }
        finally
        {
            try { var j = Path.Combine(dsSandbox, "escape_junction"); if (Directory.Exists(j)) Directory.Delete(j, false); } catch { }
            try { if (Directory.Exists(dsSandbox)) Directory.Delete(dsSandbox, true); } catch { }
            try { if (Directory.Exists(dsOutside)) Directory.Delete(dsOutside, true); } catch { }
        }

        // 13. RamCleanerService (Native Win32/NT Kernel RAM Cleaner & Safety Guards)
        Assert(RamCleanerService.Strategies.Count == 7 && RamCleanerService.Strategies.Select(s => s.Id).Distinct().Count() == 7,
            "RamCleanerService exposes all 7 unique strategies (RAM-01..RAM-07)");
        Assert(RamCleanerService.Strategies.Count(s => s.DefaultSelected) == 5,
            "RamCleanerService defaults to 5 safe everyday strategies (RAM-06/07 opt-in)");
        Assert(RamCleanerService.IsProtectedProcessName("System") &&
               RamCleanerService.IsProtectedProcessName("MsMpEng") &&
               RamCleanerService.IsProtectedProcessName("dwm") &&
               RamCleanerService.IsProtectedProcessName("vgk") &&
               RamCleanerService.IsProtectedProcessName("WSOC") &&
               !RamCleanerService.IsProtectedProcessName("notepad"),
            "RamCleanerService protects kernel, Defender, DWM, anti-cheat & WSOC processes");

        var ramSnap = orch.RamCleaner.CaptureSnapshot();
        Assert(ramSnap.TotalPhysMb > 512 && ramSnap.UsedPercent is >= 0 and <= 100 && ramSnap.CommitLimitMb >= ramSnap.CommitTotalMb,
            $"RamCleanerService.CaptureSnapshot returned valid metrics ({ramSnap.UsedPhysMb:N0}/{ramSnap.TotalPhysMb:N0} MB, Cache={ramSnap.SystemCacheMb:N0} MB)");

        var topProcs = orch.RamCleaner.ListTopProcesses(25);
        Assert(topProcs.Count > 0 && topProcs[0].WorkingSetMb >= 0,
            $"RamCleanerService.ListTopProcesses returned {topProcs.Count} live process(es)");

        var ramDry = await orch.RamCleaner.OptimizeAsync(RamCleanerService.Strategies.Select(s => s.Id), dryRun: true, skipForeground: true);
        Assert(ramDry.WasDryRun && ramDry.StrategyResults.Count == 7 && ramDry.StrategyResults.All(r => r.WasDryRun && r.Succeeded),
            "RamCleanerService dry-run previews all 7 strategies with zero memory changes");

        var guardTrim = orch.RamCleaner.TrimSelectedProcesses([4, Environment.ProcessId], dryRun: false, skipForeground: true);
        Assert(guardTrim.Trimmed == 0 && guardTrim.Skipped == 2,
            "RamCleanerService.TrimSelectedProcesses refuses System (PID 4) & own WSOC process");

        Assert(RamCleanerService.EstimateSeconds(["RAM-01", "RAM-02"], dryRun: true) <
               RamCleanerService.EstimateSeconds(["RAM-01", "RAM-02"], dryRun: false),
            "RamCleanerService.EstimateSeconds scales dry-run vs live accurately");

        // 14. EnterpriseLoggingService (DFIR / SOC Single-Click Telemetry Toggle)
        Assert(EnterpriseLoggingService.CriticalDfirChannels.Count == 37 &&
               EnterpriseLoggingService.AuditSubcategories.Count == 27 &&
               EnterpriseLoggingService.AsrRuleIds.Count == 4,
            "EnterpriseLoggingService defines 37 DFIR channels, 27 Audit Policies & 4 ASR GUIDs");
        Assert(EnterpriseLoggingService.GetTargetLogSizeBytes("Security", false) == 1_073_741_824L &&
               EnterpriseLoggingService.GetTargetLogSizeBytes("Microsoft-Windows-Sysmon/Operational", false) == 1_073_741_824L &&
               EnterpriseLoggingService.GetTargetLogSizeBytes("Microsoft-Windows-PowerShell/Operational", false) == 536_870_912L &&
               EnterpriseLoggingService.GetTargetLogSizeBytes("Microsoft-Windows-WMI-Activity/Operational", false) == 268_435_456L &&
               EnterpriseLoggingService.GetTargetLogSizeBytes("Security", true) == 134_217_728L,
            "EnterpriseLoggingService applies exact Standard & Compact log sizing rules");
        Assert(EnterpriseLoggingService.IsChannelMatchForAutoEnable("Microsoft-Windows-Foo/Operational") &&
               EnterpriseLoggingService.IsChannelMatchForAutoEnable("Microsoft-Windows-Foo/Admin") &&
               !EnterpriseLoggingService.IsChannelMatchForAutoEnable("Microsoft-Windows-Foo/Debug") &&
               !EnterpriseLoggingService.IsChannelMatchForAutoEnable("Microsoft-Windows-Foo/Trace"),
            "EnterpriseLoggingService auto-enable filter skips Debug/Trace channels");

        var entStatus = await orch.EnterpriseLogging.InspectStatusAsync();
        Assert(entStatus.OverallState is "ACTIVE" or "PARTIAL" or "OFF" && entStatus.TotalSampleChannels == 6,
            $"EnterpriseLoggingService.InspectStatusAsync returned '{entStatus.OverallState}' ({entStatus.EnabledSampleChannels}/6 DFIR samples)");

        var entOnDry = await orch.EnterpriseLogging.EnableAsync(new EnterpriseLoggingOptions(InstallSysmon: true), dryRun: true);
        Assert(entOnDry.WasDryRun && entOnDry.WasEnableAction && entOnDry.Details.Any(d => d.Contains("Critical DFIR channels")),
            "EnterpriseLoggingService.EnableAsync dry-run previews all DFIR components without system changes");

        var entOffDry = await orch.EnterpriseLogging.DisableAsync(dryRun: true);
        Assert(entOffDry.WasDryRun && !entOffDry.WasEnableAction && entOffDry.Details.Count > 0,
            "EnterpriseLoggingService.DisableAsync dry-run previews safe revert cleanly");
    }
    finally
    {
        try { if (Directory.Exists(loggerDir)) Directory.Delete(loggerDir, true); } catch { }
    }
}

Console.WriteLine("============================================================");
Console.WriteLine($"  RESULTS: {passed} PASSED, {failed} FAILED");
Console.WriteLine("============================================================");
return failed == 0 ? 0 : 1;
