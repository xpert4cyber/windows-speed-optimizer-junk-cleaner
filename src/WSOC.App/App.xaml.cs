using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;
using Wsoc.Core.Telemetry;

namespace Wsoc.App;

public partial class App : System.Windows.Application
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    private const int AttachParentProcess = -1;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = e.Args;
        if (args.Length > 0 && !IsOnlyStartPageArg(args))
        {
            await RunCliModeAsync(args);
            return;
        }

        var startPage = ExtractValueArg(args, "--page") ?? "Dashboard";
        var window = new MainWindow(startPage);
        MainWindow = window;
        window.Show();
    }

    private static bool IsOnlyStartPageArg(string[] args) =>
        args.Length == 2 && args[0].Equals("--page", StringComparison.OrdinalIgnoreCase);

    private async Task RunCliModeAsync(string[] args)
    {
        var shotDir = ExtractValueArg(args, "--screenshot");
        if (!string.IsNullOrWhiteSpace(shotDir))
        {
            await CaptureScreenshotsAsync(shotDir);
            Shutdown(0);
            return;
        }

        var attached = AttachConsole(AttachParentProcess);
        try
        {
            string action = "";
            var dryRun = false;
            var silent = false;
            var devCache = false;
            var hiberOff = false;
            var doRepair = false;
            var moduleList = "";
            var reportFormat = "";
            var outputPath = "";

            for (var i = 0; i < args.Length; i++)
            {
                var a = args[i].Trim();
                var upper = a.ToUpperInvariant();
                if (upper is "/?" or "-?" or "/HELP" or "--HELP" or "-H")
                {
                    PrintHelp();
                    Shutdown(0);
                    return;
                }
                else if (upper is "/SCAN" or "--SCAN") action = "SCAN";
                else if (upper is "/ALL" or "--ALL") action = "ALL";
                else if (upper is "/RAM" or "--RAM") action = "RAM";
                else if (upper is "/CLEAN" or "--CLEAN") action = "CLEAN";
                else if (upper is "/BOOST" or "--BOOST" or "--OPTIMIZE" or "/OPTIMIZE") action = "OPTIMIZE";
                else if (upper is "/GAMING" or "--GAMING") action = "GAMING";
                else if (upper is "/AUDIT" or "--AUDIT" or "--SOC" or "--HARDENING") action = "AUDIT";
                else if (upper is "/LOGS" or "--LOGS") action = "LOGS";
                else if (upper is "/ENTERPRISE-LOGS-ON" or "--ENTERPRISE-LOGS-ON") action = "ENTLOGSON";
                else if (upper is "/ENTERPRISE-LOGS-OFF" or "--ENTERPRISE-LOGS-OFF") action = "ENTLOGSOFF";
                else if (upper is "/DEEPSCAN" or "--DEEPSCAN") action = "DEEPSCAN";
                else if (upper is "/DRIVERS" or "--DRIVERS") action = "DRIVERS";
                else if (upper is "/NET" or "--NET") action = "NET";
                else if (upper is "/DIAG" or "--DIAG") action = "DIAG";
                else if (upper is "/RESTORE" or "--RESTORE") action = "RESTORE";
                else if (upper is "/REPAIR" or "--REPAIR") doRepair = true;
                else if (upper is "/DRYRUN" or "--DRYRUN") dryRun = true;
                else if (upper is "/SILENT" or "--SILENT" or "/YES" or "--YES") silent = true;
                else if (upper is "/DEVCACHE" or "--DEVCACHE") devCache = true;
                else if (upper is "/HIBEROFF" or "--HIBEROFF") hiberOff = true;
                else if (upper.StartsWith("/MODULE:", StringComparison.Ordinal)) { action = "MODULE"; moduleList = a[8..]; }
                else if (upper.StartsWith("--MODULE:", StringComparison.Ordinal)) { action = "MODULE"; moduleList = a[9..]; }
                else if (upper is "--REPORT" && i + 1 < args.Length) reportFormat = args[++i].ToLowerInvariant();
                else if (upper.StartsWith("--REPORT=", StringComparison.Ordinal)) reportFormat = a[9..].ToLowerInvariant();
                else if (upper is "--OUTPUT" && i + 1 < args.Length) outputPath = args[++i];
                else if (upper.StartsWith("--OUTPUT=", StringComparison.Ordinal)) outputPath = a[9..];
            }

            if (string.IsNullOrEmpty(action) && doRepair) action = "REPAIR";
            if (string.IsNullOrEmpty(action) && dryRun) action = "SCAN";
            if (string.IsNullOrEmpty(action) && !string.IsNullOrEmpty(reportFormat)) action = "SCAN";

            var orchestrator = new WsocOrchestrator();
            orchestrator.Logger.EntryLogged += entry => Console.WriteLine(entry.FormattedLine);

            Console.WriteLine($"WSOC Enterprise v{WsocOrchestrator.Version} — Built-In CLI Engine (DryRun={dryRun}, Silent={silent})");
            var snapshot = await orchestrator.Detector.CaptureSnapshotAsync(orchestrator.Logger.WorkspaceDir);
            var opts = new RunOptions(dryRun, devCache, hiberOff, CreateRestorePoint: !dryRun, Silent: silent);

            IReadOnlyList<ModuleExecutionResult>? modResults = null;
            GamingAssessment? gaming = null;
            DriverAuditResult? drivers = null;
            SecurityAuditResult? security = null;
            LogsScanSummary? logs = null;
            NetworkOverview? network = null;
            IReadOnlyList<LatencyBenchmarkItem>? latBench = null;
            IReadOnlyList<DnsBenchmarkItem>? dnsBench = null;

            switch (action)
            {
                case "SCAN":
                {
                    var scan = await orchestrator.RunFullSystemScanAsync(devCache);
                    snapshot = scan.Snapshot;
                    modResults = scan.JunkResults.Concat(scan.OptimizerResults).ToList();
                    gaming = scan.Gaming;
                    drivers = scan.Drivers;
                    security = scan.Security;
                    logs = scan.Logs;
                    network = scan.Network;
                    Console.WriteLine($"Health Index: {scan.Scores.OverallScore}/100 ({scan.Scores.Grade}) | Reclaimable: {scan.ReclaimableJunkBytes / (1024d * 1024d):N1} MB | Bottlenecks: {scan.Bottlenecks.Count} | Event Logs: {logs.TotalEventLogs} | Hardening Index: {security.SecurityScore}/100");
                    break;
                }
                case "ALL":
                    modResults = await orchestrator.RunFullOptimizationAsync(snapshot, opts);
                    break;
                case "RAM":
                {
                    var ramIds = RamCleanerService.Strategies.Where(s => s.DefaultSelected).Select(s => s.Id).ToList();
                    var ramRes = await orchestrator.RamCleaner.OptimizeAsync(ramIds, dryRun, skipForeground: true);
                    Console.WriteLine($"RAM Cleaner ({(dryRun ? "Dry-Run" : "Live")}): Before={ramRes.Before.UsedPhysMb:N0}/{ramRes.Before.TotalPhysMb:N0} MB ({ramRes.Before.UsedPercent:N1}%) | After={ramRes.After.UsedPhysMb:N0} MB ({ramRes.After.UsedPercent:N1}%) | Freed={ramRes.FreedPhysMb:N1} MB | Cache={ramRes.Before.SystemCacheMb:N0} MB | Trimmed={ramRes.TrimmedProcesses}");
                    break;
                }
                case "CLEAN":
                    modResults = await orchestrator.RunJunkOptimizerAsync(snapshot, opts);
                    break;
                case "OPTIMIZE":
                    modResults = await orchestrator.RunPerformanceEngineAsync(snapshot, opts);
                    break;
                case "MODULE":
                    var ids = moduleList.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
                    modResults = await orchestrator.RunModulesAsync(ids, snapshot, opts);
                    break;
                case "LOGS":
                    logs = await orchestrator.LogsManager.ScanAllLogsAsync();
                    Console.WriteLine($"Event Logs: {logs.TotalEventLogs} ({logs.EnabledEventLogs} enabled, {logs.DisabledEventLogs} disabled, {logs.TotalEventLogMb:N1} MB) | Disk Logs: {logs.ThirdPartyLogFiles.Count} ({logs.TotalDiskLogFilesMb:N1} MB)");
                    break;
                case "ENTLOGSON":
                {
                    var elr = await orchestrator.EnterpriseLogging.EnableAsync(new EnterpriseLoggingOptions(), dryRun);
                    Console.WriteLine(elr.Summary);
                    foreach (var d in elr.Details) Console.WriteLine("  " + d);
                    break;
                }
                case "ENTLOGSOFF":
                {
                    var elr = await orchestrator.EnterpriseLogging.DisableAsync(dryRun);
                    Console.WriteLine(elr.Summary);
                    foreach (var d in elr.Details) Console.WriteLine("  " + d);
                    break;
                }
                case "DEEPSCAN":
                {
                    var deep = await orchestrator.DeepScanner.ScanAllDrivesAsync();
                    Console.WriteLine($"Drives: {string.Join(", ", deep.DrivesScanned)} | Dirs: {deep.DirectoriesScanned:N0} | Files: {deep.FilesInspected:N0} | App/OS Logs: {deep.AllAppAndOsLogs.Count:N0} ({deep.TotalLogsMb:N1} MB across {deep.DistinctAppsWithLogs} apps/OS) | Safe Junk: {deep.TotalSafeJunkMb:N1} MB | Review: {deep.TotalReviewJunkMb:N1} MB | Time: {deep.Duration.TotalSeconds:N1}s");
                    if (!string.IsNullOrEmpty(outputPath) && reportFormat == "csv")
                    {
                        await DeepDriveScannerService.ExportDeepScanCsvAsync(deep, outputPath);
                        Console.WriteLine($"[OK] Deep scan CSV saved: {outputPath}");
                        reportFormat = "";
                    }
                    break;
                }
                case "GAMING":
                    gaming = await orchestrator.Gaming.AssessAsync(snapshot);
                    Console.WriteLine($"Gaming Readiness Score: {gaming.ReadinessScore}/100");
                    if (!dryRun)
                        await orchestrator.Gaming.ApplySafeGamingProfileAsync(snapshot, includeHags: false, includeWindowedAndVrr: true, includeDesktopPowerPlan: true, pruneStaleShaders: true, dryRun: false);
                    break;
                case "AUDIT":
                    logs = await orchestrator.LogsManager.ScanAllLogsAsync();
                    security = await orchestrator.Security.AuditAsync(snapshot, logs);
                    Console.WriteLine($"Windows Hardening Index: {security.SecurityScore}/100 ({security.PostureGrade}) | Controls: {security.Findings.Count}");
                    break;
                case "DRIVERS":
                    drivers = await orchestrator.Drivers.AuditDriversAsync(scanWindowsUpdate: false);
                    Console.WriteLine($"Drivers Inventoried: {drivers.Drivers.Count} | Attention Needed: {drivers.Drivers.Count(d => d.NeedsAttention)}");
                    break;
                case "NET":
                    network = await orchestrator.Network.GetOverviewAsync();
                    latBench = await orchestrator.Network.RunLatencyBenchmarkAsync();
                    dnsBench = await orchestrator.Network.RunDnsBenchmarkAsync();
                    Console.WriteLine($"TCP AutoTuning: {network.TcpAutoTuning} | RSS: {network.TcpRss}");
                    break;
                case "DIAG":
                    gaming = await orchestrator.Gaming.AssessAsync(snapshot);
                    security = await orchestrator.Security.AuditAsync(snapshot);
                    network = await orchestrator.Network.GetOverviewAsync();
                    break;
                case "RESTORE":
                    var backups = orchestrator.Vault.ListBackups();
                    if (backups.Count == 0) Console.WriteLine("[INFO] No WSOC backups found.");
                    else await orchestrator.Vault.RestoreBackupAsync(backups[0].DirectoryPath, dryRun);
                    break;
                case "REPAIR":
                    if (!dryRun) await orchestrator.Repair.RunFullDeepRepairAsync(includeWinsockReset: false, Console.WriteLine);
                    else Console.WriteLine("[DRY-RUN] Would run DISM /RestoreHealth, SFC /scannow, and CHKDSK /scan.");
                    break;
            }

            if (doRepair && action != "REPAIR" && !dryRun)
                await orchestrator.Repair.RunFullDeepRepairAsync(includeWinsockReset: false, Console.WriteLine);

            if (!string.IsNullOrEmpty(reportFormat))
            {
                gaming ??= await orchestrator.Gaming.AssessAsync(snapshot);
                security ??= await orchestrator.Security.AuditAsync(snapshot, logs);
                var reclaimBytes = modResults?.Sum(r => r.BytesAffected) ?? 0;
                var scores = ScoringEngine.Compute(snapshot, reclaimBytes, gaming, security);
                var report = new WsocEnterpriseReport(
                    $"WSOC-{DateTime.Now:yyyyMMddHHmmss}", WsocOrchestrator.Version, DateTime.Now,
                    snapshot, scores, modResults, gaming, drivers, security, network, latBench, dnsBench,
                    orchestrator.Logger.GetEntries().TakeLast(200).ToList());

                var ext = reportFormat is "json" or "csv" or "html" ? reportFormat : "html";
                var outFile = string.IsNullOrWhiteSpace(outputPath)
                    ? Path.Combine(orchestrator.Logger.LogsDir, $"WSOC_Report_{DateTime.Now:yyyyMMdd_HHmmss}.{ext}")
                    : outputPath;

                var (filePath, hash) = ext switch
                {
                    "json" => await ReportExporter.ExportJsonAsync(report, outFile),
                    "csv" => await ReportExporter.ExportCsvAsync(report, outFile),
                    _ => await ReportExporter.ExportHtmlAsync(report, outFile)
                };
                Console.WriteLine($"[OK] Enterprise {ext.ToUpperInvariant()} report saved: {filePath}");
                Console.WriteLine($"[SHA-256] {hash}");
            }

            Shutdown(0);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[ERROR] {ex.Message}");
            Shutdown(1);
        }
        finally
        {
            if (attached) FreeConsole();
        }
    }

    private async Task CaptureScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var win = new MainWindow("Dashboard", silentModeForCapture: true)
        {
            Width = 1380,
            Height = 840,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -2200,
            Top = 0,
            ShowInTaskbar = false
        };
        win.Show();
        await Task.Delay(1500);
        await win.LoadAllPreviewDataForCaptureAsync();
        await Task.Delay(900);

        string[] pages = ["Dashboard", "RamCleaner", "Cleaner", "Optimizer", "Logs", "Gaming", "Drivers", "Security"];
        foreach (var page in pages)
        {
            win.NavigateToPage(page);
            await Task.Delay(600);
            win.UpdateLayout();
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            SaveVisualPng(win, Path.Combine(outDir, $"wsoc-ui-{page.ToLowerInvariant()}.png"));
        }

        win.Close();
    }

    private static void SaveVisualPng(FrameworkElement element, string filePath)
    {
        var w = Math.Max(1, (int)Math.Ceiling(element.ActualWidth));
        var h = Math.Max(1, (int)Math.Ceiling(element.ActualHeight));
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }

    private static string? ExtractValueArg(string[] args, string flag)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                return args[i + 1];
            if (args[i].StartsWith(flag + "=", StringComparison.OrdinalIgnoreCase))
                return args[i][(flag.Length + 1)..];
        }
        return null;
    }

    private static void PrintHelp()
    {
        Console.WriteLine($"""
WSOC Enterprise v{WsocOrchestrator.Version} — All-in-One Windows Optimizer, Logs & Security Suite
Usage: WSOC.exe [OPTIONS]

Actions:
  --scan                    Whole-system diagnostic scan (specs, storage, bottlenecks, logs, gaming, security)
  --all                     Run full Junk Cleaner + Performance Engine suite
  --ram                     Run safe native Win32/NT kernel RAM Cleaner (RAM-01..05)
  --clean                   Run Junk Cleaner modules (CLN-01..CLN-13 + Recycle Bin + Prefetch)
  --optimize                Run Performance Engine modules (OPT-01..OPT-13)
  --logs                    Scan all Windows Event Logs & third-party disk logs
  --enterprise-logs-on      Enable Enterprise DFIR / SOC logging (with rollback snapshot)
  --enterprise-logs-off     Revert / turn off Enterprise DFIR logging (core logs protected)
  --deepscan                Uncapped all-drives & directories scan for all app logs & junk
  --gaming                  Assess & apply safe Gaming Ready profile
  --audit                   Run Lynis-style Windows Security Auditing & Hardening scan
  --drivers                 Inventory signed PnP drivers & official vendor portals
  --net                     Run network adapter, latency/jitter & DNS benchmarks
  --repair                  Run DISM /RestoreHealth, SFC /scannow & CHKDSK /scan
  --restore                 Revert registry, power plan & fsutil from latest backup
  --module:CLN-01,OPT-02    Run specific module codes

Modifiers:
  --dryrun                  Simulate every action with zero system modifications
  --silent                  Unattended mode (no prompts)
  --devcache                Include pip/npm/NuGet caches
  --hiberoff                Allow disabling hibernation on Desktops
  --report html|json|csv    Export Enterprise Compliance Report with SHA-256 hash
  --output <path>           Custom output file path for --report
  --help                    Show this help text
""");
    }
}
