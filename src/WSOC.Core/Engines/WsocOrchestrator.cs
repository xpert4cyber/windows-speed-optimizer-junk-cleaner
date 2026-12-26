using Wsoc.Core.Models;
using Wsoc.Core.Safety;
using Wsoc.Core.Telemetry;

namespace Wsoc.Core.Engines;

/// <summary>
/// Unified facade coordinating all WSOC v3.0 Enterprise engines for both WPF GUI and headless CLI.
/// Zero external batch scripts — everything executes natively inside WSOC.exe.
/// </summary>
public sealed class WsocOrchestrator
{
    public const string Version = "3.0.0";

    public WsocLogger Logger { get; }
    public BackupVaultService Vault { get; }
    public RestorePointService RestorePoints { get; }
    public SystemDetector Detector { get; }
    public RamCleanerService RamCleaner { get; }
    public CleanupEngine Cleanup { get; }
    public OptimizerEngine Optimizer { get; }
    public GamingEngine Gaming { get; }
    public DriverCenterService Drivers { get; }
    public StartupManagerService Startup { get; }
    public WindowsHardeningEngine Hardening { get; }
    public SocSecurityService Security { get; }
    public WindowsLogsService LogsManager { get; }
    public EnterpriseLoggingService EnterpriseLogging { get; }
    public DeepDriveScannerService DeepScanner { get; }
    public NetworkService Network { get; }
    public RepairService Repair { get; }

    public WsocOrchestrator(string? workspaceDir = null)
    {
        Logger = new WsocLogger(workspaceDir);
        Vault = new BackupVaultService(Logger);
        RestorePoints = new RestorePointService(Logger);
        Detector = new SystemDetector();
        RamCleaner = new RamCleanerService(Logger);
        Cleanup = new CleanupEngine(Logger);
        Optimizer = new OptimizerEngine(Logger, Vault);
        Gaming = new GamingEngine(Logger, Vault, Cleanup);
        Drivers = new DriverCenterService(Logger);
        Startup = new StartupManagerService(Logger);
        Hardening = new WindowsHardeningEngine(Logger, Vault);
        Security = new SocSecurityService(Logger, Startup, Hardening);
        LogsManager = new WindowsLogsService(Logger);
        EnterpriseLogging = new EnterpriseLoggingService(Logger);
        DeepScanner = new DeepDriveScannerService(Logger);
        Network = new NetworkService(Logger);
        Repair = new RepairService(Logger);
    }

    public async Task<IReadOnlyList<ModuleExecutionResult>> RunModulesAsync(
        IEnumerable<string> moduleIds,
        SystemSnapshot snapshot,
        RunOptions options,
        Action<int, int, string>? onProgress = null)
    {
        var keys = moduleIds
            .Select(ModuleCatalog.ToEngineKey)
            .Where(k => k.Length == 1 && "ABCDEFGHIJKLMNOPQRSTUVWXYZ".Contains(k, StringComparison.Ordinal))
            .Distinct()
            .ToList();

        var results = new List<ModuleExecutionResult>();
        var needsBackup = !options.DryRun && keys.Any(k => "PQSTUVX".Contains(k, StringComparison.Ordinal));
        var needsRestorePoint = !options.DryRun && options.CreateRestorePoint && needsBackup;

        if (needsRestorePoint)
        {
            onProgress?.Invoke(0, keys.Count, "Creating System Restore Point...");
            await RestorePoints.CreateAsync("WSOC v3.0 Pre-Optimization Backup", options.CancellationToken).ConfigureAwait(false);
        }

        if (needsBackup)
        {
            Vault.ResetSession();
            await Vault.EnsureRunBackupAsync(snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, "WSOC v3.0 Module Run", options.CancellationToken)
                .ConfigureAwait(false);
        }

        for (var i = 0; i < keys.Count; i++)
        {
            options.CancellationToken.ThrowIfCancellationRequested();
            var key = keys[i];
            var code = ModuleCatalog.ToDisplayCode(key);
            var desc = ModuleCatalog.AllModules.FirstOrDefault(m => m.Id == code);
            onProgress?.Invoke(i, keys.Count, $"[{code}] {desc?.Name ?? key}");

            var res = ModuleCatalog.IsCleanerKey(key)
                ? await Cleanup.RunModuleAsync(key, snapshot, options).ConfigureAwait(false)
                : await Optimizer.RunModuleAsync(key, snapshot, options).ConfigureAwait(false);
            results.Add(res with { ModuleId = code });
        }

        onProgress?.Invoke(keys.Count, keys.Count, options.DryRun ? "Dry-Run scan completed." : "Optimization completed.");
        return results;
    }

    public Task<IReadOnlyList<ModuleExecutionResult>> RunFullOptimizationAsync(SystemSnapshot snapshot, RunOptions options, Action<int, int, string>? onProgress = null)
        => RunModulesAsync(ModuleCatalog.AllModules.Select(m => m.Id), snapshot, options, onProgress);

    public Task<IReadOnlyList<ModuleExecutionResult>> RunJunkOptimizerAsync(SystemSnapshot snapshot, RunOptions options, Action<int, int, string>? onProgress = null)
        => RunModulesAsync(ModuleCatalog.CleanerModules.Select(m => m.Id).Concat(["OPT-05", "OPT-13"]), snapshot, options, onProgress);

    public Task<IReadOnlyList<ModuleExecutionResult>> RunPerformanceEngineAsync(SystemSnapshot snapshot, RunOptions options, Action<int, int, string>? onProgress = null)
        => RunModulesAsync(ModuleCatalog.OptimizerModules.Select(m => m.Id), snapshot, options, onProgress);

    /// <summary>
    /// Runs a comprehensive read-only Whole System Scan across hardware, storage,
    /// slow-system bottlenecks, all Windows & third-party logs, Junk Cleaner reclaimable space,
    /// Gaming Readiness, Driver Center, Network stack, and Lynis-style Security Hardening.
    /// </summary>
    public async Task<FullSystemScanResult> RunFullSystemScanAsync(
        bool includeDevCaches,
        Action<int, string>? onStage = null,
        CancellationToken ct = default)
    {
        Logger.Section("SCAN", "Starting Comprehensive Whole System Diagnostic Scan");

        onStage?.Invoke(10, "[1/4] Scanning hardware specifications, storage health & pending reboot...");
        var snapshot = await Detector.CaptureSnapshotAsync(Logger.WorkspaceDir, ct).ConfigureAwait(false);

        onStage?.Invoke(28, "[2/4] Running fast parallel scans (Junk Cleaner, Logs, Gaming, Drivers & Network)...");
        // Fast Whole-System Scan skips slow DISM /AnalyzeComponentStore (CLN-13) and defrag /A (OPT-02),
        // which remain available inside Junk Cleaner and Performance Engine for deep runs.
        var fastJunkIds = ModuleCatalog.CleanerModules.Select(m => m.Id)
            .Where(id => id != "CLN-13")
            .Concat(["OPT-05", "OPT-13"])
            .ToList();
        var junkTask = RunModulesAsync(fastJunkIds, snapshot, new RunOptions(DryRun: true, IncludeDevCaches: includeDevCaches, CancellationToken: ct));
        var logsTask = LogsManager.ScanAllLogsAsync(ct);
        var gamingTask = Gaming.AssessAsync(snapshot, ct);
        var driversTask = Drivers.AuditDriversAsync(scanWindowsUpdate: false, ct);
        var netTask = Network.GetOverviewAsync(ct);

        await Task.WhenAll(junkTask, logsTask, gamingTask, driversTask, netTask).ConfigureAwait(false);
        var junkRes = junkTask.Result;
        var logs = logsTask.Result;
        var gaming = gamingTask.Result;
        var drivers = driversTask.Result;
        var network = netTask.Result;
        var reclaimBytes = junkRes.Sum(r => r.BytesAffected);

        onStage?.Invoke(78, "[3/4] Running Lynis-style Windows Security Auditing & Hardening assessment...");
        var security = await Security.AuditAsync(snapshot, logs, ct).ConfigureAwait(false);

        onStage?.Invoke(92, "[4/4] Analyzing slow-system bottlenecks & computing Health Index...");
        var scores = ScoringEngine.Compute(snapshot, reclaimBytes, gaming, security);
        var bottlenecks = DetectBottlenecks(snapshot, reclaimBytes, gaming, drivers, security, logs, network);

        onStage?.Invoke(100, $"Whole System Scan complete — {bottlenecks.Count} finding(s) analyzed.");
        Logger.Ok("SCAN", $"Whole System Scan completed: Health={scores.OverallScore}/100 ({scores.Grade}), Reclaimable={reclaimBytes / (1024d * 1024d):N1} MB, Bottlenecks={bottlenecks.Count}, EventLogs={logs.TotalEventLogs}, Hardening={security.SecurityScore}/100.");

        return new FullSystemScanResult(
            snapshot, scores, bottlenecks, junkRes, [], reclaimBytes,
            gaming, drivers, security, logs, network, DateTime.Now);
    }

    public static IReadOnlyList<SystemBottleneck> DetectBottlenecks(
        SystemSnapshot snap,
        long reclaimBytes,
        GamingAssessment gaming,
        DriverAuditResult drivers,
        SecurityAuditResult security,
        LogsScanSummary logs,
        NetworkOverview network)
    {
        var list = new List<SystemBottleneck>();

        if (snap.PendingReboot)
            list.Add(new("BN-REBOOT", "HIGH", "OS Updates", "Pending Windows reboot slows servicing & blocks WU cleanup",
                string.Join("; ", snap.PendingRebootReasons), "Restart Windows to finish staged updates and unlock full optimization.", "Dashboard"));

        foreach (var d in snap.Drives.Where(dr => dr.IsLowSpace))
            list.Add(new("BN-DISK-" + d.Root.TrimEnd(':'), "CRITICAL", "Storage", $"SSD/Drive {d.Root} is below 15% free space (write slowdown risk)",
                $"{d.FreeGb:N1} GB free ({d.FreePercent:N1}%)", "Run Junk Cleaner to reclaim cache space and keep >=15% free.", "Cleaner"));

        if (!snap.TrimEnabled)
            list.Add(new("BN-TRIM", "HIGH", "Storage", "NTFS/ReFS SSD TRIM appears disabled",
                "DisableDeleteNotify != 0", "Run Performance Engine -> Storage TRIM & Drive Optimization.", "Optimizer"));

        if (snap.RamUsedPercent >= 82)
            list.Add(new("BN-RAM", "HIGH", "Memory", "High live RAM pressure detected",
                $"{snap.RamUsedPercent:N1}% used ({snap.AvailableRamGb:N1} GB free)", "Open RAM Cleaner to trim idle working sets & standby cache safely.", "RamCleaner"));

        var reclaimMb = reclaimBytes / (1024d * 1024d);
        if (reclaimMb >= 250)
            list.Add(new("BN-JUNK", reclaimMb > 2048 ? "HIGH" : "MEDIUM", "Junk Cleaner",
                "Significant disposable cache & temp bloat reclaimable",
                $"{reclaimMb:N1} MB ({reclaimMb / 1024d:N2} GB)", "Open Junk Cleaner and run cleanup safely.", "Cleaner"));

        if (logs.OversizedEventLogCount > 0)
            list.Add(new("BN-EVTLOG", "MEDIUM", "Windows Logs",
                "Oversized Windows Event Log(s) (>=10 MB) detected",
                $"{logs.OversizedEventLogCount} oversized log(s) ({logs.TotalEventLogMb:N1} MB total)", "Inspect or trim bloated non-Security logs in Windows Logs Manager.", "Logs"));

        if (logs.TotalDiskLogFilesMb >= 50)
            list.Add(new("BN-DISKLOG", "LOW", "3rd-Party Logs",
                "Accumulated OS / third-party disk log files (.log/.etl/.dmp)",
                $"{logs.ThirdPartyLogFiles.Count} files ({logs.TotalDiskLogFilesMb:N1} MB)", "Review & prune unlocked stale disk logs in Windows Logs Manager.", "Logs"));

        var subOptDisplays = gaming.Displays.Where(d => !d.IsOptimal).ToList();
        if (subOptDisplays.Count > 0)
            list.Add(new("BN-HZ", "MEDIUM", "Gaming Display", "Monitor running below maximum supported refresh rate",
                string.Join(", ", subOptDisplays.Select(x => $"{x.CurrentRefreshHz}Hz vs {x.MaxSupportedRefreshHz}Hz")),
                "Raise refresh rate in Gaming Ready -> Adjust Monitor Hz.", "Gaming"));

        if (!gaming.GameDvrDisabled)
            list.Add(new("BN-DVR", "LOW", "Gaming Overhead", "Background GameDVR capture overhead is active",
                "GameDVR Enabled", "Apply safe Gaming Ready profile to stop background capture.", "Gaming"));

        var oldDrivers = drivers.Drivers.Count(d => d.NeedsAttention);
        if (oldDrivers > 0)
            list.Add(new("BN-DRV", "MEDIUM", "Drivers", "Aging or flagged signed drivers detected",
                $"{oldDrivers} driver(s) needing review", "Check Driver Center & scan Windows Update WHQL drivers.", "Drivers"));

        if (!network.IsHealthy)
            list.Add(new("BN-NET", "MEDIUM", "Network Stack", "TCP Auto-Tuning or RSS is not in optimal state",
                $"AutoTuning={network.TcpAutoTuning}, RSS={network.TcpRss}", "Verify TCP stack in Network Toolkit.", "Network"));

        var secFails = security.Findings.Count(f => f.Status == CheckStatus.Fail);
        var secWarns = security.Findings.Count(f => f.Status == CheckStatus.Warn);
        if (secFails > 0 || secWarns >= 3)
            list.Add(new("BN-SEC", secFails > 0 ? "CRITICAL" : "MEDIUM", "Security Audit",
                "Windows security hardening gaps identified",
                $"Hardening Index {security.SecurityScore}/100 ({secFails} fail, {secWarns} warn)",
                "Open SOC Security Audit & Hardening to apply safe remediations.", "Security"));

        var enabledStartups = security.StartupEntries.Count(s => s.IsEnabled);
        if (enabledStartups >= 10)
            list.Add(new("BN-START", "MEDIUM", "Boot Speed", "High number of enabled startup entries slows login",
                $"{enabledStartups} active startup item(s)", "Disable non-essential items safely in Startup Manager.", "Startup"));

        if (list.Count == 0)
            list.Add(new("BN-OK", "INFO", "Overall Health", "No major slow-system bottlenecks detected",
                "Healthy Baseline", "Keep periodic checks scheduled.", "Dashboard"));

        return list.OrderBy(b => b.Severity switch { "CRITICAL" => 0, "HIGH" => 1, "MEDIUM" => 2, "LOW" => 3, _ => 4 }).ToList();
    }
}
