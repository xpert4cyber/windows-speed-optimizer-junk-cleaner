using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Wsoc.App.Services;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;
using Wsoc.Core.Telemetry;

namespace Wsoc.App;

public partial class MainWindow : Window
{
    private readonly WsocOrchestrator _wsoc = new();
    private readonly SoundService _sound = new();
    private readonly DispatcherTimer _telemetryTimer;
    private readonly ObservableCollection<TextBlock> _consoleLines = new();
    private readonly HashSet<string> _selectedCleanerIds = new(ModuleCatalog.CleanerModules.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _selectedOptimizerIds = new(ModuleCatalog.OptimizerModules.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _selectedHardeningIds = new(StringComparer.OrdinalIgnoreCase);

    private System.Windows.Input.Cursor? _rocketCursor;
    private System.Windows.Input.Cursor? _rocketBoostCursor;

    private SystemSnapshot? _snapshot;
    private FullSystemScanResult? _fullScan;
    private GamingAssessment? _gaming;
    private DriverAuditResult? _drivers;
    private SecurityAuditResult? _security;
    private LogsScanSummary? _logsSummary;
    private DeepDriveScanResult? _deepScan;
    private NetworkOverview? _network;
    private IReadOnlyList<LatencyBenchmarkItem>? _latencyBench;
    private IReadOnlyList<DnsBenchmarkItem>? _dnsBench;
    private IReadOnlyList<ModuleExecutionResult>? _lastCleanResults;
    private IReadOnlyList<ModuleExecutionResult>? _lastBoostResults;
    private IReadOnlyList<StartupEntryInfo>? _startupEntries;
    private long _estimatedReclaimBytes;
    private string _currentPage = "Dashboard";
    private bool _includeDevCaches;
    private bool _allowHiberOffDesktop;
    private bool _createRestorePoint = true;
    private CancellationTokenSource? _busyCts;
    private readonly Stopwatch _busyWatch = new();
    private readonly DispatcherTimer _busyTimer;
    private int _busyEstimatedSeconds;
    private int _busyLastPercent = -1;
    private int _busyRunId;
    private bool _isScanning;
    private int _scanProgressPct;
    private string _scanStageText = "";
    private System.Windows.Controls.ProgressBar? _dashboardScanBar;
    private TextBlock? _dashboardScanStage;
    private bool _hardeningSelectionInitialized;
    private string? _lastLogsBanner;
    private bool _lastLogsBannerWarn;
    private string? _lastGamingBanner;
    private string? _lastSecurityBanner;
    private string? _lastDriversBanner;
    private string? _lastRepairBanner;
    private string? _lastStartupBanner;
    private string? _lastDeepJunkBanner;
    private string _deepLogsFilter = "All"; // All, Safe, Protected
    private string _deepLogsSearch = "";
    private string _deepLogsAppFilter = "All Apps";
    private string _deepJunkFilter = "All"; // All, Safe, Review
    private readonly HashSet<string> _selectedDeepJunkPaths = new(StringComparer.OrdinalIgnoreCase);

    private TextBlock? _liveCpuText;
    private TextBlock? _liveRamText;
    private Controls.SparklineChart? _cpuSpark;
    private Controls.SparklineChart? _ramSpark;
    private readonly List<double> _cpuHistory = new();
    private readonly List<double> _ramHistory = new();

    public MainWindow(string startPage = "Dashboard", bool silentModeForCapture = false)
    {
        InitializeComponent();
        _currentPage = startPage;
        ConsoleList.ItemsSource = _consoleLines;
        if (silentModeForCapture) _sound.SetSilentForSession(true);

        _busyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _busyTimer.Tick += BusyTimer_Tick;

        LoadRocketCursors();
        ApplyCursorPreference();
        UpdateAudioCursorButtons();

        // Keep realistic rocket boost cursor consistent on EVERY clickable control (including XAML buttons/toggles)
        AddHandler(System.Windows.UIElement.MouseEnterEvent, new RoutedEventHandler((_, e) =>
        {
            var cur = e.OriginalSource as DependencyObject;
            for (var depth = 0; depth < 4 && cur is not null; depth++, cur = VisualTreeHelper.GetParent(cur))
            {
                if (cur is System.Windows.Controls.Primitives.ButtonBase bb)
                {
                    bb.Cursor = (_sound.RocketCursorEnabled && _rocketBoostCursor is not null)
                        ? _rocketBoostCursor
                        : System.Windows.Input.Cursors.Hand;
                    return;
                }
                if (cur is System.Windows.Controls.ComboBox cb)
                {
                    cb.Cursor = (_sound.RocketCursorEnabled && _rocketBoostCursor is not null)
                        ? _rocketBoostCursor
                        : System.Windows.Input.Cursors.Hand;
                    return;
                }
                if (cur is System.Windows.Controls.TextBox tb)
                {
                    tb.Cursor = (_sound.RocketCursorEnabled && _rocketCursor is not null)
                        ? _rocketCursor
                        : System.Windows.Input.Cursors.IBeam;
                    return;
                }
            }
        }), true);

        // Global subtle click SFX on buttons & nav buttons (skip controls with custom SFX)
        AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,
            new RoutedEventHandler((_, e) =>
            {
                if (!silentModeForCapture && e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase b &&
                    b != SoundToggleBtn && b != CursorToggleBtn && b != BusyCancelBtn && b != GlobalDryRunCheck &&
                    !Equals(b.Tag, "ToggleLog"))
                {
                    _sound.PlayClick();
                }
            }), true);

        _wsoc.Logger.EntryLogged += entry =>
        {
            Dispatcher.BeginInvoke(() => AppendConsoleEntry(entry));
        };

        _telemetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _telemetryTimer.Tick += TelemetryTimer_Tick;

        Loaded += async (_, _) =>
        {
            UpdateAdminChrome();
            if (!silentModeForCapture) _sound.PlayStartup();
            _wsoc.Logger.Info("WSOC", $"WSOC Enterprise v{WsocOrchestrator.Version} ready (100% built-in engine, Dry-Run Safe Mode: ON).");
            await RefreshSnapshotAsync();
            _telemetryTimer.Start();
            NavigateToPage(_currentPage);
        };

        Closing += (_, _) =>
        {
            _telemetryTimer.Stop();
            _busyTimer.Stop();
            SafeCancel(_busyCts);
            if (!silentModeForCapture) _sound.PlayShutdownSync();
        };
    }

    private void LoadRocketCursors()
    {
        try
        {
            var s1 = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/wsoc-rocket.cur"))?.Stream;
            if (s1 is not null) _rocketCursor = new System.Windows.Input.Cursor(s1);
            var s2 = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/wsoc-rocket-boost.cur"))?.Stream;
            if (s2 is not null) _rocketBoostCursor = new System.Windows.Input.Cursor(s2);
        }
        catch { }
    }

    private void ApplyCursorPreference()
    {
        if (_sound.RocketCursorEnabled && _rocketCursor is not null)
        {
            Cursor = _rocketCursor;
            Mouse.OverrideCursor = null;
        }
        else
        {
            Cursor = System.Windows.Input.Cursors.Arrow;
            Mouse.OverrideCursor = null;
        }
    }

    private void UpdateAudioCursorButtons()
    {
        SoundToggleBtn.Content = _sound.SoundEnabled ? "SFX: ON" : "SFX: OFF";
        CursorToggleBtn.Content = _sound.RocketCursorEnabled ? "Rocket: ON" : "Rocket: OFF";
    }

    private void ToggleSound_Click(object sender, RoutedEventArgs e)
    {
        var next = !_sound.SoundEnabled;
        _sound.SetSoundEnabled(next);
        UpdateAudioCursorButtons();
        _sound.PlayToggleConfirmation(next);
    }

    private void ToggleRocketCursor_Click(object sender, RoutedEventArgs e)
    {
        _sound.SetRocketCursorEnabled(!_sound.RocketCursorEnabled);
        ApplyCursorPreference();
        UpdateAudioCursorButtons();
        _sound.PlayToggle(_sound.RocketCursorEnabled);
    }

    public async Task LoadAllPreviewDataForCaptureAsync()
    {
        _fullScan = await _wsoc.RunFullSystemScanAsync(includeDevCaches: false);
        _snapshot = _fullScan.Snapshot;
        _lastCleanResults = _fullScan.JunkResults;
        _lastBoostResults = _fullScan.OptimizerResults;
        _estimatedReclaimBytes = _fullScan.ReclaimableJunkBytes;
        _gaming = _fullScan.Gaming;
        _drivers = _fullScan.Drivers;
        _security = _fullScan.Security;
        _logsSummary = _fullScan.Logs;
        _entLogStatus = await _wsoc.EnterpriseLogging.InspectStatusAsync();
        _network = _fullScan.Network;
        _startupEntries = _security.StartupEntries;
        _deepScan = await _wsoc.DeepScanner.ScanAllDrivesAsync();
        _selectedDiskLogPaths.Clear();
        foreach (var f in _deepScan.AllAppAndOsLogs.Where(x => x.IsSafeToClean))
            _selectedDiskLogPaths.Add(f.FullPath);
        _selectedDeepJunkPaths.Clear();
        foreach (var j in _deepScan.JunkCandidates.Where(x => x.IsSafeToClean))
            _selectedDeepJunkPaths.Add(j.FullPath);

        for (var i = 0; i < 18; i++)
        {
            _cpuHistory.Add(_wsoc.Detector.SampleCpuPercent() + (i % 3 == 0 ? 6 : 2));
            _ramHistory.Add(SystemDetector.SampleMemory().UsedPercent);
        }
        RenderCurrentPage();
    }

    public void NavigateToPage(string page)
    {
        _currentPage = page;
        var navMap = new Dictionary<string, System.Windows.Controls.RadioButton>(StringComparer.OrdinalIgnoreCase)
        {
            ["Dashboard"] = NavDashboard,
            ["RamCleaner"] = NavRamCleaner,
            ["Cleaner"] = NavCleaner,
            ["Optimizer"] = NavOptimizer,
            ["Logs"] = NavLogs,
            ["Gaming"] = NavGaming,
            ["Drivers"] = NavDrivers,
            ["Security"] = NavSecurity,
            ["Network"] = NavNetwork,
            ["Repair"] = NavRepair,
            ["Startup"] = NavStartup,
            ["Enterprise"] = NavEnterprise
        };
        if (navMap.TryGetValue(page, out var rb)) rb.IsChecked = true;

        var (title, sub) = page switch
        {
            "RamCleaner" => ("RAM Cleaner", "Native Win32 & NT kernel memory optimization — Standby, working sets & page combining"),
            "Cleaner" => ("Junk Cleaner", "ACL-safe cleanup preserving NTFS permissions, Downloads, cookies, passwords & active shaders"),
            "Optimizer" => ("Performance Engine", "Hardware-aware, Windows 11 24H2/26H2 native tuning with exact before/after backup rollback"),
            "Logs" => ("Windows Logs Manager", "Inspect every enabled/disabled Windows Event Log, toggle channels & audit third-party disk logs"),
            "Gaming" => ("Gaming Ready Command Center", "100% safe gaming optimization, refresh-rate check, anti-cheat preflight, runtimes & VBS trade-off matrix"),
            "Drivers" => ("Driver Center & Hardware Audit", "Official PnP signed driver inventory, Windows Update WHQL scan, driver backups & vendor portals"),
            "Security" => ("Security Auditing & Hardening (SOC)", "Lynis-style Windows auditing engine — 30+ CIS/NIST/MITRE checks, Hardening Index & safe remediation"),
            "Network" => ("Network Engineer Toolkit", "Adapter inventory, live ICMP latency/jitter/loss & UDP DNS resolver benchmarks, TCP stack verification"),
            "Repair" => ("Deep Repair & Backup Vault", "DISM /RestoreHealth, SFC /scannow, CHKDSK /scan, System Restore Points & 1-click backup rollback"),
            "Startup" => ("Startup & Persistence Manager", "Inspect Run keys & Startup folders with Authenticode verification and reversible disable/enable"),
            "Enterprise" => ("Enterprise, CLI & Verification", "WSOC.exe headless CLI builder, Task Scheduler automation, compliance reports & SHA-256 integrity"),
            _ => ("Command Dashboard", "Whole-system analysis for hardware, storage, bottlenecks, Windows logs, gaming & security")
        };
        PageTitleText.Text = title;
        PageSubtitleText.Text = sub;
        MainScroll.ScrollToTop();
        RenderCurrentPage();
    }

    private void RenderCurrentPage()
    {
        PageHost.Children.Clear();
        switch (_currentPage)
        {
            case "RamCleaner": BuildRamCleanerView(); break;
            case "Cleaner": BuildCleanerView(); break;
            case "Optimizer": BuildOptimizerView(); break;
            case "Logs": BuildLogsManagerView(); break;
            case "Gaming": BuildGamingView(); break;
            case "Drivers": BuildDriversView(); break;
            case "Security": BuildSecurityView(); break;
            case "Network": BuildNetworkView(); break;
            case "Repair": BuildRepairView(); break;
            case "Startup": BuildStartupView(); break;
            case "Enterprise": BuildEnterpriseView(); break;
            default: BuildDashboardView(); break;
        }
    }

    private async Task RefreshSnapshotAsync()
    {
        _snapshot = await _wsoc.Detector.CaptureSnapshotAsync(_wsoc.Logger.WorkspaceDir);
        UpdateAdminChrome();
        RenderCurrentPage();
    }

    private async Task RunWholeSystemScanInteractiveAsync()
    {
        if (_isScanning) return;
        _isScanning = true;
        _scanProgressPct = 4;
        _scanStageText = "Initializing comprehensive Windows system scan...";
        _sound.PlayScanStart();
        RenderCurrentPage();

        await RunBusyAsync("Scanning Whole Windows System", async (ct, progress) =>
        {
            try
            {
                _fullScan = await _wsoc.RunFullSystemScanAsync(_includeDevCaches, (pct, msg) =>
                {
                    progress.Report(new TaskProgressReport(pct, msg));
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (!_isScanning) return;
                        _scanProgressPct = pct;
                        _scanStageText = msg;
                        if (_currentPage == "Dashboard")
                        {
                            if (_dashboardScanBar is not null) _dashboardScanBar.Value = Math.Clamp(pct, 0, 100);
                            if (_dashboardScanStage is not null) _dashboardScanStage.Text = msg;
                        }
                    });
                }, ct);

                _snapshot = _fullScan.Snapshot;
                _lastCleanResults = _fullScan.JunkResults;
                _lastBoostResults = _fullScan.OptimizerResults;
                _estimatedReclaimBytes = _fullScan.ReclaimableJunkBytes;
                _gaming = _fullScan.Gaming;
                _drivers = _fullScan.Drivers;
                _security = _fullScan.Security;
                _logsSummary = _fullScan.Logs;
                _network = _fullScan.Network;
                _startupEntries = _security.StartupEntries;

                UpdateAdminChrome();
                if (_fullScan.Bottlenecks.Any(b => b.Severity is "CRITICAL" or "HIGH"))
                    _sound.PlayWarning();
                else
                    _sound.PlaySuccess();
            }
            finally
            {
                _isScanning = false;
                _scanProgressPct = 0;
                _scanStageText = "";
                _dashboardScanBar = null;
                _dashboardScanStage = null;
                RenderCurrentPage();
            }
        }, estimatedSeconds: 26);
    }

    private async Task RunDeepAllDriveScanInteractiveAsync(string? navigateAfter = null)
    {
        if (_isScanning) return;
        _isScanning = true;
        _scanProgressPct = 2;
        _scanStageText = "Indexing installed Windows software & preparing all-drives deep scan...";
        _sound.PlayScanStart();
        if (_currentPage == "Dashboard") RenderCurrentPage();

        await RunBusyAsync("Deep Scanning ALL Fixed Drives & Directories", async (ct, prog) =>
        {
            var uiProgress = new DispatcherProgress<TaskProgressReport>(Dispatcher, rep =>
            {
                prog.Report(rep);
                if (!_isScanning) return;
                _scanProgressPct = rep.Percent;
                _scanStageText = rep.Stage;
                if (_currentPage == "Dashboard")
                {
                    if (_dashboardScanBar is not null) _dashboardScanBar.Value = Math.Clamp(rep.Percent, 0, 100);
                    if (_dashboardScanStage is not null) _dashboardScanStage.Text = rep.Stage;
                }
            });

            try
            {
                _deepScan = await _wsoc.DeepScanner.ScanAllDrivesAsync(null, uiProgress, ct);
                _selectedDiskLogPaths.Clear();
                foreach (var f in _deepScan.AllAppAndOsLogs.Where(x => x.IsSafeToClean))
                    _selectedDiskLogPaths.Add(f.FullPath);
                _selectedDeepJunkPaths.Clear();
                foreach (var j in _deepScan.JunkCandidates.Where(x => x.IsSafeToClean))
                    _selectedDeepJunkPaths.Add(j.FullPath);
                _lastLogsBanner = $"Deep Scan complete ({TimeEstimateHelper.FormatDuration(_deepScan.Duration)}): {_deepScan.DirectoriesScanned:N0} dirs, {_deepScan.FilesInspected:N0} files across [{string.Join(", ", _deepScan.DrivesScanned)}] — {_deepScan.AllAppAndOsLogs.Count:N0} logs ({_deepScan.TotalLogsMb:N1} MB) across {_deepScan.DistinctAppsWithLogs} apps/OS, {_deepScan.JunkCandidates.Count(j => j.IsSafeToClean):N0} safe junk files ({_deepScan.TotalSafeJunkMb:N1} MB).";
                _lastLogsBannerWarn = _deepScan.WasCancelled;
                _lastDeepJunkBanner = $"Deep Scan: {_deepScan.JunkCandidates.Count(j => j.IsSafeToClean):N0} safe extra junk files ({_deepScan.TotalSafeJunkMb:N1} MB) + {_deepScan.JunkCandidates.Count(j => !j.IsSafeToClean):N0} review items ({_deepScan.TotalReviewJunkMb:N1} MB).";
                if (_deepScan.WasCancelled) _sound.PlayCancel(); else _sound.PlaySuccess();
            }
            finally
            {
                _isScanning = false;
                _scanProgressPct = 0;
                _scanStageText = "";
                _dashboardScanBar = null;
                _dashboardScanStage = null;
                if (!string.IsNullOrEmpty(navigateAfter)) NavigateToPage(navigateAfter);
                else RenderCurrentPage();
            }
        }, estimatedSeconds: 45);
    }

    private void UpdateAdminChrome()
    {
        var isAdmin = SystemDetector.IsAdministrator();
        AdminDot.Fill = BrushHex(isAdmin ? "#10B981" : "#F59E0B");
        AdminStatusText.Text = isAdmin ? "Administrator Active" : "Standard User Mode";
        SidebarElevateBtn.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;
        if (_snapshot is not null)
        {
            DeviceRoleText.Text = _snapshot.BatteryPercent.HasValue
                ? $"{_snapshot.PowerRole} • {_snapshot.BatteryPercent}%"
                : _snapshot.PowerRole;
        }
    }

    private void TelemetryTimer_Tick(object? sender, EventArgs e)
    {
        var cpu = _wsoc.Detector.SampleCpuPercent();
        var mem = SystemDetector.SampleMemory();
        _cpuHistory.Add(cpu);
        _ramHistory.Add(mem.UsedPercent);
        if (_cpuHistory.Count > 36) _cpuHistory.RemoveAt(0);
        if (_ramHistory.Count > 36) _ramHistory.RemoveAt(0);

        if (_currentPage == "Dashboard" && !_isScanning)
        {
            if (_liveCpuText is not null) _liveCpuText.Text = $"{cpu:N1}%";
            if (_liveRamText is not null) _liveRamText.Text = $"{mem.UsedPercent:N1}% ({mem.TotalGb - mem.AvailableGb:N1}/{mem.TotalGb:N1} GB)";
            _cpuSpark?.PushValue(cpu);
            _ramSpark?.PushValue(mem.UsedPercent);
        }
        else if (_currentPage == "RamCleaner" && !_isScanning)
        {
            UpdateRamPageLiveMetrics();
        }
        _ = CheckOptInRamAutoCleanAsync(mem.UsedPercent);
    }

    private bool IsDryRun => GlobalDryRunCheck.IsChecked == true;

    private void BusyTimer_Tick(object? sender, EventArgs e)
    {
        var elapsed = _busyWatch.Elapsed;
        BusyElapsedText.Text = $"Elapsed: {TimeEstimateHelper.FormatDuration(elapsed)}" +
            (_busyEstimatedSeconds > 0 ? $"  •  Est. Total: {TimeEstimateHelper.FormatCompactEstimate(_busyEstimatedSeconds)}" : "");

        var eta = TimeEstimateHelper.ComputeEtaRemaining(elapsed, _busyEstimatedSeconds, Math.Max(0, _busyLastPercent));
        BusyEtaText.Text = eta.HasValue
            ? $"ETA Remaining: ~{TimeEstimateHelper.FormatDuration(eta.Value)}"
            : "ETA Remaining: Calculating...";

        // Subtle pulse dot
        BusyPulseDot.Opacity = ((int)(elapsed.TotalMilliseconds / 450) % 2 == 0) ? 1.0 : 0.45;
    }

    private static void SafeCancel(CancellationTokenSource? cts)
    {
        if (cts is null) return;
        try
        {
            if (!cts.IsCancellationRequested)
                cts.Cancel();
        }
        catch (ObjectDisposedException) { }
    }

    private void BusyCancel_Click(object sender, RoutedEventArgs e)
    {
        var cts = _busyCts;
        if (cts is null) return;
        try { if (cts.IsCancellationRequested) return; }
        catch (ObjectDisposedException) { return; }
        _sound.PlayCancel();
        BusyCancelBtn.IsEnabled = false;
        BusyText.Text = "Cancelling safely at next checkpoint...";
        SafeCancel(cts);
    }

    private Task RunBusyAsync(string title, Func<CancellationToken, Task> work, int estimatedSeconds = 0)
        => RunBusyAsync(title, (ct, _) => work(ct), estimatedSeconds);

    private async Task RunBusyAsync(
        string title,
        Func<CancellationToken, IProgress<TaskProgressReport>, Task> work,
        int estimatedSeconds = 0)
    {
        var previousCts = _busyCts;
        var localCts = new CancellationTokenSource();
        _busyCts = localCts;
        SafeCancel(previousCts);
        var myRunId = ++_busyRunId;
        _busyEstimatedSeconds = estimatedSeconds;
        _busyLastPercent = -1;

        BusyTitle.Text = title;
        BusyText.Text = "Starting task...";
        BusyPctText.Text = estimatedSeconds > 0 ? TimeEstimateHelper.FormatCompactEstimate(estimatedSeconds) : "LIVE";
        BusyProgress.IsIndeterminate = true;
        BusyProgress.Value = 0;
        BusyCancelBtn.IsEnabled = true;
        BusyElapsedText.Text = "Elapsed: 00:00" + (estimatedSeconds > 0 ? $"  •  Est. Total: {TimeEstimateHelper.FormatCompactEstimate(estimatedSeconds)}" : "");
        BusyEtaText.Text = estimatedSeconds > 0 ? $"ETA Remaining: ~{TimeEstimateHelper.FormatDuration(TimeSpan.FromSeconds(estimatedSeconds))}" : "ETA Remaining: Calculating...";
        BusyToast.Visibility = Visibility.Visible;

        _busyWatch.Restart();
        _busyTimer.Start();

        var progress = new DispatcherProgress<TaskProgressReport>(Dispatcher, rep =>
        {
            if (myRunId != _busyRunId) return;
            var pct = Math.Clamp(rep.Percent, 0, 100);
            _busyLastPercent = pct;
            if (!string.IsNullOrWhiteSpace(rep.Stage))
                BusyText.Text = rep.Stage;
            if (pct > 0)
            {
                BusyProgress.IsIndeterminate = false;
                BusyProgress.Value = pct;
                BusyPctText.Text = $"{pct}%";
            }
        });

        try
        {
            await work(localCts.Token, progress);
        }
        catch (OperationCanceledException)
        {
            _wsoc.Logger.Warn("TASK", $"Cancelled: {title}");
        }
        catch (Exception ex)
        {
            _sound.PlayWarning();
            _wsoc.Logger.Error("TASK", ex.Message);
            System.Windows.MessageBox.Show($"An error occurred: {ex.Message}", "WSOC Enterprise", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (ReferenceEquals(_busyCts, localCts))
                _busyCts = null;
            if (myRunId == _busyRunId)
            {
                _busyTimer.Stop();
                _busyWatch.Stop();
                BusyToast.Visibility = Visibility.Collapsed;
            }
            localCts.Dispose();
        }
    }

    private static int? ExtractPercentFromToolLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(line, @"(\d{1,3})(?:\.\d+)?\s*%");
        if (m.Success && int.TryParse(m.Groups[1].Value, out var pct) && pct is >= 0 and <= 100)
            return pct;
        return null;
    }

    private void AppendConsoleEntry(LogEntry entry)
    {
        var colorHex = entry.Level switch
        {
            LogLevel.Ok => "#34D399",
            LogLevel.DryRun => "#38BDF8",
            LogLevel.Warn => "#FBBF24",
            LogLevel.Error or LogLevel.Blocked => "#F87171",
            LogLevel.Section => "#7DD3FC",
            LogLevel.Skip => "#94A3B8",
            _ => "#CBD5E1"
        };
        var tb = new TextBlock
        {
            Text = entry.FormattedLine,
            Foreground = BrushHex(colorHex),
            TextWrapping = TextWrapping.NoWrap,
            Margin = new Thickness(0, 1, 0, 1)
        };
        _consoleLines.Add(tb);
        while (_consoleLines.Count > 500) _consoleLines.RemoveAt(0);
        ConsoleList.ScrollIntoView(tb);
    }

    private async void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton rb && rb.Tag is string page)
        {
            NavigateToPage(page);
            if (_isScanning) return; // Allow browsing tabs without cancelling an active Whole/Deep scan
            if (_snapshot is null) await RefreshSnapshotAsync();
            if (page == "Gaming" && _gaming is null && _snapshot is not null)
            {
                _sound.PlayScanStart();
                await RunBusyAsync("Analyzing Gaming Readiness", async ct => { _gaming = await _wsoc.Gaming.AssessAsync(_snapshot, ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 10);
            }
            else if (page == "Drivers" && _drivers is null)
            {
                _sound.PlayScanStart();
                await RunBusyAsync("Inventorying Signed Drivers", async ct => { _drivers = await _wsoc.Drivers.AuditDriversAsync(false, ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 12);
            }
            else if (page == "Security" && _security is null && _snapshot is not null)
            {
                _sound.PlayScanStart();
                await RunBusyAsync("Running Lynis-Style Security Audit", async ct => { _security = await _wsoc.Security.AuditAsync(_snapshot, _logsSummary, ct); _startupEntries = _security.StartupEntries; _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 15);
            }
            else if (page == "Logs" && _logsSummary is null)
            {
                _sound.PlayScanStart();
                await RunBusyAsync("Scanning Windows & 3rd-Party Logs", async ct => { _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 10);
            }
            else if (page == "Network" && _network is null)
            {
                _sound.PlayScanStart();
                await RunBusyAsync("Inspecting Network Adapters", async ct => { _network = await _wsoc.Network.GetOverviewAsync(ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 6);
            }
            else if (page == "Startup" && _startupEntries is null)
            {
                _sound.PlayScanStart();
                await RunBusyAsync("Scanning Startup & Signatures", async ct => { _startupEntries = await _wsoc.Startup.ListAllAsync(true, ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 8);
            }
        }
    }

    private void GlobalDryRun_Changed(object sender, RoutedEventArgs e)
    {
        if (GlobalDryRunCheck is null) return;
        GlobalDryRunCheck.ToolTip = IsDryRun
            ? "Active: DRY-RUN SAFE (preview only, zero changes) — click to switch to LIVE APPLY"
            : "Active: LIVE APPLY (modifies Windows with backup snapshots) — click to return to DRY-RUN SAFE";
        if (IsLoaded && PageHost is not null)
        {
            _sound.PlayToggle(!IsDryRun);
            RenderCurrentPage();
        }
    }

    private void Elevate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"--page {_currentPage}",
                Verb = "runas",
                UseShellExecute = true
            });
            Close();
        }
        catch (Exception ex)
        {
            _sound.PlayWarning();
            _wsoc.Logger.Warn("UAC", $"Elevation cancelled or failed: {ex.Message}");
        }
    }

    private void ToggleConsole_Click(object sender, RoutedEventArgs e) =>
        ConsoleDrawer.Visibility = ConsoleDrawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;

    private void ClearConsole_Click(object sender, RoutedEventArgs e) => _consoleLines.Clear();
    private void OpenLogs_Click(object sender, RoutedEventArgs e) => ProcessRunner.TryOpenPath(_wsoc.Logger.WorkspaceDir);

    private async void QuickExportReport_Click(object sender, RoutedEventArgs e) =>
        await ExportReportInteractiveAsync("html");

    private async Task ExportReportInteractiveAsync(string format)
    {
        if (_snapshot is null) await RefreshSnapshotAsync();
        var sfd = new Microsoft.Win32.SaveFileDialog
        {
            Title = $"Export WSOC Enterprise {format.ToUpperInvariant()} Report",
            FileName = $"WSOC_Report_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.{format}",
            Filter = format switch
            {
                "json" => "JSON Report (*.json)|*.json",
                "csv" => "CSV Spreadsheet (*.csv)|*.csv",
                _ => "HTML Compliance Report (*.html)|*.html"
            }
        };
        if (sfd.ShowDialog() != true) return;

        await RunBusyAsync($"Generating {format.ToUpperInvariant()} compliance report...", async ct =>
        {
            var combined = (_lastCleanResults ?? []).Concat(_lastBoostResults ?? []).ToList();
            var scores = ScoringEngine.Compute(_snapshot!, _estimatedReclaimBytes, _gaming, _security);
            var report = new WsocEnterpriseReport(
                $"WSOC-{DateTime.Now:yyyyMMddHHmmss}", WsocOrchestrator.Version, DateTime.Now,
                _snapshot!, scores, combined.Count > 0 ? combined : null, _gaming, _drivers, _security,
                _network, _latencyBench, _dnsBench, _wsoc.Logger.GetEntries().TakeLast(250).ToList());

            var (path, sha) = format switch
            {
                "json" => await ReportExporter.ExportJsonAsync(report, sfd.FileName, ct),
                "csv" => await ReportExporter.ExportCsvAsync(report, sfd.FileName, ct),
                _ => await ReportExporter.ExportHtmlAsync(report, sfd.FileName, ct)
            };
            _sound.PlaySuccess();
            _wsoc.Logger.Ok("REPORT", $"Exported {format.ToUpperInvariant()} report -> {path} | SHA-256: {sha}");
            System.Windows.MessageBox.Show($"Report exported successfully!\n\nFile: {path}\nSHA-256: {sha}", "WSOC Report Exported", MessageBoxButton.OK, MessageBoxImage.Information);
        });
    }

    // Shared UI Helpers
    private static SolidColorBrush BrushHex(string hex) =>
        new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    private Border MakeCard(UIElement child, bool hero = false, Thickness? margin = null) => new()
    {
        Style = (Style)FindResource(hero ? "WsocHeroCard" : "WsocCard"),
        Child = child,
        Margin = margin ?? new Thickness(0, 0, 0, 14)
    };

    private static Border MakeBadge(string text, string bgHex, string fgHex, string? borderHex = null) => new()
    {
        Background = BrushHex(bgHex),
        BorderBrush = BrushHex(borderHex ?? fgHex),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(8, 2, 8, 2),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, Foreground = BrushHex(fgHex), FontSize = 10.5, FontWeight = FontWeights.Bold }
    };

    private static Border MakeStatusBadge(CheckStatus status) => status switch
    {
        CheckStatus.Pass => MakeBadge("PASS", "#082C22", "#34D399", "#10B981"),
        CheckStatus.Warn => MakeBadge("WARN", "#2D1E08", "#FBBF24", "#F59E0B"),
        CheckStatus.Fail => MakeBadge("FAIL", "#331016", "#F87171", "#EF4444"),
        CheckStatus.Info => MakeBadge("INFO", "#0B2440", "#7DD3FC", "#38BDF8"),
        _ => MakeBadge("N/A", "#1E293B", "#94A3B8", "#334155")
    };

    private static Border MakeSeverityBadge(string severity) => severity.ToUpperInvariant() switch
    {
        "CRITICAL" => MakeBadge("CRITICAL", "#3B0F17", "#FCA5A5", "#EF4444"),
        "HIGH" => MakeBadge("HIGH", "#331C08", "#FCD34D", "#F59E0B"),
        "MEDIUM" => MakeBadge("MEDIUM", "#0B2440", "#7DD3FC", "#38BDF8"),
        "LOW" => MakeBadge("LOW", "#112438", "#94A3B8", "#475569"),
        _ => MakeBadge("HEALTHY", "#082C22", "#34D399", "#10B981")
    };

    private static Border MakeRiskBadge(RiskLevel risk) => risk switch
    {
        RiskLevel.ZeroRisk => MakeBadge("ZERO RISK", "#082C22", "#34D399", "#10B981"),
        RiskLevel.LowRisk => MakeBadge("LOW RISK", "#0B2440", "#7DD3FC", "#38BDF8"),
        RiskLevel.HardwareAware => MakeBadge("DEVICE-AWARE", "#0B2440", "#38BDF8", "#0284C7"),
        RiskLevel.RequiresReboot => MakeBadge("REBOOT REQ", "#2D1E08", "#FBBF24", "#F59E0B"),
        RiskLevel.AdvisoryOnly => MakeBadge("ADVISORY", "#1E1B4B", "#C4B5FD", "#8B5CF6"),
        _ => MakeBadge("ELEVATED", "#331016", "#FCA5A5", "#EF4444")
    };

    private System.Windows.Controls.Button MakeBtn(string label, RoutedEventHandler onClick, string styleKey = "SecondaryButton", Thickness? margin = null)
    {
        var btn = new System.Windows.Controls.Button
        {
            Content = label,
            Style = (Style)FindResource(styleKey),
            Margin = margin ?? new Thickness(0, 0, 8, 0),
            Cursor = (_sound.RocketCursorEnabled && _rocketBoostCursor is not null) ? _rocketBoostCursor : System.Windows.Input.Cursors.Hand
        };
        btn.Click += onClick;
        return btn;
    }

    private static TextBlock MakeSectionHeader(string text, string? subtitle = null) => new()
    {
        Text = subtitle is null ? text : $"{text}  —  {subtitle}",
        FontSize = 14.5,
        FontWeight = FontWeights.Bold,
        Foreground = BrushHex("#F8FAFC"),
        Margin = new Thickness(0, 4, 0, 10)
    };

    private static Border MakeEtaBadge(int seconds) =>
        MakeBadge($"EST {TimeEstimateHelper.FormatCompactEstimate(seconds)}", "#0A203A", "#7DD3FC", "#1E3A5F");

    private static Border MakeInfoBanner(string text, string bgHex = "#0B223D", string borderHex = "#38BDF8", string fgHex = "#E0F2FE") => new()
    {
        Background = BrushHex(bgHex),
        BorderBrush = BrushHex(borderHex),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(14, 10, 14, 10),
        Margin = new Thickness(0, 0, 0, 14),
        Child = new TextBlock { Text = text, Foreground = BrushHex(fgHex), FontSize = 12.2, TextWrapping = TextWrapping.Wrap }
    };

    private sealed class DispatcherProgress<T>(Dispatcher dispatcher, Action<T> handler) : IProgress<T>
    {
        public void Report(T value)
        {
            if (dispatcher.CheckAccess()) handler(value);
            else if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(() => handler(value));
        }
    }
}
