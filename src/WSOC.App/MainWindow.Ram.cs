using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Wsoc.App.Controls;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;

namespace Wsoc.App;

public partial class MainWindow
{
    private readonly HashSet<string> _selectedRamStrategyIds = new(
        RamCleanerService.Strategies.Where(s => s.DefaultSelected).Select(s => s.Id),
        StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<int> _selectedRamPids = new();

    private RamMemorySnapshot? _ramSnapshot;
    private RamCleanResult? _lastRamResult;
    private IReadOnlyList<RamProcessEntry>? _ramProcesses;
    private bool _ramSkipForeground = true;
    private bool _ramAutoCleanEnabled;
    private bool _ramAutoCleanRunning;
    private int _ramAutoCleanThreshold = 85;
    private DateTime _ramLastAutoCleanUtc = DateTime.MinValue;
    private string _ramProcessSearch = "";
    private string? _lastRamBanner;
    private bool _lastRamBannerWarn;

    private RadialGauge? _ramPageGauge;
    private TextBlock? _ramLiveUsedText;
    private TextBlock? _ramLiveAvailText;
    private TextBlock? _ramLiveCacheText;
    private TextBlock? _ramLiveCommitText;
    private TextBlock? _ramLivePoolsText;

    private void BuildRamCleanerView()
    {
        _ramSnapshot ??= _wsoc.RamCleaner.CaptureSnapshot();
        _ramProcesses ??= _wsoc.RamCleaner.ListTopProcesses(60, _ramSkipForeground);
        var snap = _ramSnapshot;

        var estSec = RamCleanerService.EstimateSeconds(_selectedRamStrategyIds, IsDryRun);
        var selCounter = new TextBlock
        {
            FontSize = 11.6, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 4)
        };
        void RefreshRamCounter()
        {
            var e = RamCleanerService.EstimateSeconds(_selectedRamStrategyIds, IsDryRun);
            selCounter.Text = $"Selected: {_selectedRamStrategyIds.Count} / {RamCleanerService.Strategies.Count} • Est. {TimeEstimateHelper.FormatCompactEstimate(e)}";
        }
        RefreshRamCounter();

        // 1. HERO LIVE MEMORY COMMAND CARD
        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var accent = snap.UsedPercent >= 82 ? "#EF4444" : (snap.UsedPercent >= 65 ? "#F59E0B" : "#10B981");
        _ramPageGauge = new RadialGauge { Value = (int)Math.Round(snap.UsedPercent), Label = "RAM USED %", AccentColor = accent };
        Grid.SetColumn(_ramPageGauge, 0);
        hero.Children.Add(_ramPageGauge);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        var hdrRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        hdrRow.Children.Add(new TextBlock { Text = "Native Kernel RAM Cleaner & Memory Optimizer", FontSize = 18.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 10, 0) });
        hdrRow.Children.Add(IsDryRun
            ? MakeBadge("DRY-RUN PREVIEW", "#2D1E08", "#FBBF24", "#F59E0B")
            : MakeBadge("LIVE APPLY READY", "#082C22", "#34D399", "#10B981"));
        right.Children.Add(hdrRow);

        var statsGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 2, 0, 8) };
        _ramLiveUsedText = MakeRamStatValue($"{snap.UsedPhysMb / 1024d:N2} / {snap.TotalPhysMb / 1024d:N1} GB", "#F8FAFC");
        _ramLiveAvailText = MakeRamStatValue($"{snap.AvailablePhysMb / 1024d:N2} GB", "#34D399");
        _ramLiveCacheText = MakeRamStatValue($"{snap.SystemCacheMb:N0} MB", "#38BDF8");
        var commitPct = snap.CommitLimitMb > 0 ? (snap.CommitTotalMb / snap.CommitLimitMb) * 100.0 : 0;
        _ramLiveCommitText = MakeRamStatValue($"{snap.CommitTotalMb / 1024d:N1}/{snap.CommitLimitMb / 1024d:N1} GB ({commitPct:N0}%)", "#7DD3FC");

        statsGrid.Children.Add(MakeRamStatBox("PHYSICAL USED", _ramLiveUsedText, new Thickness(0, 0, 8, 0)));
        statsGrid.Children.Add(MakeRamStatBox("AVAILABLE FREE", _ramLiveAvailText, new Thickness(0, 0, 8, 0)));
        statsGrid.Children.Add(MakeRamStatBox("STANDBY / FILE CACHE", _ramLiveCacheText, new Thickness(0, 0, 8, 0)));
        statsGrid.Children.Add(MakeRamStatBox("COMMIT CHARGE", _ramLiveCommitText, new Thickness(0)));
        right.Children.Add(statsGrid);

        _ramLivePoolsText = new TextBlock
        {
            Text = $"Kernel Paged Pool: {snap.KernelPagedMb:N0} MB  •  Non-Paged Pool: {snap.KernelNonPagedMb:N0} MB  •  Processes: {snap.ProcessCount:N0}  •  Threads: {snap.ThreadCount:N0}  •  Handles: {snap.HandleCount:N0}",
            FontSize = 11.2, Foreground = BrushHex("#94A3B8"), Margin = new Thickness(0, 0, 0, 10)
        };
        right.Children.Add(_ramLivePoolsText);

        var actionRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        var runBtn = MakeBtn(
            IsDryRun
                ? $"Preview RAM Clean ({TimeEstimateHelper.FormatCompactEstimate(estSec)})"
                : $"Clean Selected RAM ({TimeEstimateHelper.FormatCompactEstimate(estSec)})",
            async (_, _) =>
            {
                if (_selectedRamStrategyIds.Count == 0)
                {
                    System.Windows.MessageBox.Show("Select at least one RAM cleaning strategy first (or click 'Select Safe Default').", "RAM Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _sound.PlayScanStart();
                var runEst = RamCleanerService.EstimateSeconds(_selectedRamStrategyIds, IsDryRun);
                await RunBusyAsync(IsDryRun ? "Previewing RAM Cleaner Strategies" : "Optimizing Physical RAM (Kernel-Safe)", async (ct, prog) =>
                {
                    _lastRamResult = await _wsoc.RamCleaner.OptimizeAsync(_selectedRamStrategyIds, IsDryRun, _ramSkipForeground, prog, ct);
                    _ramSnapshot = _lastRamResult.After;
                    _ramProcesses = _wsoc.RamCleaner.ListTopProcesses(60, _ramSkipForeground);
                    _snapshot = await _wsoc.Detector.CaptureSnapshotAsync(_wsoc.Logger.WorkspaceDir, ct);
                    var r = _lastRamResult;
                    _lastRamBanner = r.WasDryRun
                        ? $"Dry-Run Preview: Analyzed {r.StrategyResults.Count} strategy(s). Current RAM: {r.Before.UsedPhysMb / 1024d:N2}/{r.Before.TotalPhysMb / 1024d:N1} GB ({r.Before.UsedPercent:N1}%), Standby/Cache: {r.Before.SystemCacheMb:N0} MB. Switch to LIVE APPLY to free memory."
                        : $"RAM Optimized ({r.Duration.TotalSeconds:N1}s): Freed {r.FreedPhysMb:N1} MB physical RAM ({r.Before.UsedPercent:N1}% → {r.After.UsedPercent:N1}%) • Cache delta {r.FreedCacheMb:N1} MB • {r.TrimmedProcesses} process(es) trimmed.";
                    _lastRamBannerWarn = r.WasDryRun || r.StrategyResults.Any(s => s.Skipped || !s.Succeeded);
                    if (_lastRamBannerWarn && !r.WasDryRun && r.FreedPhysMb < 1) _sound.PlayWarning();
                    else _sound.PlaySuccess();
                    RenderCurrentPage();
                }, estimatedSeconds: runEst);
            }, IsDryRun ? "PrimaryButton" : "WarnButton", new Thickness(0, 0, 8, 4));
        actionRow.Children.Add(runBtn);

        actionRow.Children.Add(MakeBtn("Refresh Telemetry", (_, _) =>
        {
            _ramSnapshot = _wsoc.RamCleaner.CaptureSnapshot();
            _ramProcesses = _wsoc.RamCleaner.ListTopProcesses(60, _ramSkipForeground);
            _sound.PlaySuccess();
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4)));
        var bSafe = MakeBtn("Select Safe Default", (_, _) =>
        {
            _selectedRamStrategyIds.Clear();
            foreach (var s in RamCleanerService.Strategies.Where(x => x.DefaultSelected)) _selectedRamStrategyIds.Add(s.Id);
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        bSafe.Padding = new Thickness(10, 5, 10, 5); bSafe.FontSize = 11.2;
        var bAll = MakeBtn("Select All", (_, _) =>
        {
            foreach (var s in RamCleanerService.Strategies) _selectedRamStrategyIds.Add(s.Id);
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        bAll.Padding = new Thickness(10, 5, 10, 5); bAll.FontSize = 11.2;
        var bNone = MakeBtn("Deselect All", (_, _) =>
        {
            _selectedRamStrategyIds.Clear();
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 4, 4));
        bNone.Padding = new Thickness(10, 5, 10, 5); bNone.FontSize = 11.2;
        actionRow.Children.Add(bSafe);
        actionRow.Children.Add(bAll);
        actionRow.Children.Add(bNone);
        actionRow.Children.Add(selCounter);
        right.Children.Add(actionRow);

        var optRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var fgChk = new System.Windows.Controls.CheckBox
        {
            Content = "Skip active foreground app / game (prevents FPS stutter)",
            IsChecked = _ramSkipForeground, Margin = new Thickness(0, 0, 18, 2)
        };
        fgChk.Checked += (_, _) => { _ramSkipForeground = true; _ramProcesses = _wsoc.RamCleaner.ListTopProcesses(60, true); RenderCurrentPage(); };
        fgChk.Unchecked += (_, _) => { _ramSkipForeground = false; _ramProcesses = _wsoc.RamCleaner.ListTopProcesses(60, false); RenderCurrentPage(); };
        optRow.Children.Add(fgChk);

        var autoChk = new System.Windows.Controls.CheckBox
        {
            Content = "Opt-in auto-clean while WSOC is open (LIVE mode only) at RAM ≥",
            IsChecked = _ramAutoCleanEnabled, Margin = new Thickness(0, 0, 6, 2),
            ToolTip = "OFF by default. When enabled and LIVE APPLY is active, runs safe RAM-01..05 once per 60s if RAM exceeds threshold."
        };
        autoChk.Checked += (_, _) => _ramAutoCleanEnabled = true;
        autoChk.Unchecked += (_, _) => _ramAutoCleanEnabled = false;
        optRow.Children.Add(autoChk);

        var thrCombo = new System.Windows.Controls.ComboBox { Width = 72, Height = 26, Margin = new Thickness(0, 0, 0, 2) };
        foreach (var pct in new[] { 75, 80, 85, 90 }) thrCombo.Items.Add($"{pct}%");
        thrCombo.SelectedItem = $"{_ramAutoCleanThreshold}%";
        thrCombo.SelectionChanged += (_, _) =>
        {
            var txt = thrCombo.SelectedItem?.ToString()?.TrimEnd('%');
            if (int.TryParse(txt, out var v)) _ramAutoCleanThreshold = v;
        };
        optRow.Children.Add(thrCombo);
        right.Children.Add(optRow);

        Grid.SetColumn(right, 1);
        hero.Children.Add(right);
        PageHost.Children.Add(MakeCard(hero, hero: true));

        if (!string.IsNullOrWhiteSpace(_lastRamBanner))
        {
            PageHost.Children.Add(MakeInfoBanner(
                _lastRamBanner,
                _lastRamBannerWarn ? "#2D1E08" : "#082C22",
                _lastRamBannerWarn ? "#F59E0B" : "#10B981",
                _lastRamBannerWarn ? "#FDE68A" : "#A7F3D0"));
        }

        // 2. STRATEGY CARDS (RAM-01 .. RAM-07)
        PageHost.Children.Add(MakeSectionHeader("RAM Cleaning Strategies (100% Native Win32 / NT Kernel)", "Same APIs as Sysinternals RAMMap • Zero Snake-Oil"));
        foreach (var s in RamCleanerService.Strategies)
        {
            var lastRes = _lastRamResult?.StrategyResults.FirstOrDefault(r => r.Id == s.Id);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var cb = new System.Windows.Controls.CheckBox { IsChecked = _selectedRamStrategyIds.Contains(s.Id), VerticalAlignment = VerticalAlignment.Center };
            cb.Checked += (_, _) => { _selectedRamStrategyIds.Add(s.Id); RefreshRamCounter(); };
            cb.Unchecked += (_, _) => { _selectedRamStrategyIds.Remove(s.Id); RefreshRamCounter(); };
            Grid.SetColumn(cb, 0); g.Children.Add(cb);

            var pill = new Border
            {
                Height = 28, Padding = new Thickness(8, 2, 8, 2), CornerRadius = new CornerRadius(7),
                Background = BrushHex("#0B2E27"), BorderBrush = BrushHex("#10B981"), BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Child = new TextBlock { Text = s.Id, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = BrushHex("#6EE7B7"), FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, monospace"), VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(pill, 1); g.Children.Add(pill);

            var info = new StackPanel { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var tr = new WrapPanel();
            tr.Children.Add(new TextBlock { Text = s.Name, FontSize = 13.2, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            tr.Children.Add(MakeRiskBadge(s.Risk));
            if (s.RequiresAdmin)
            {
                var adm = MakeBadge("ADMIN REQ", "#2D1E08", "#FBBF24", "#F59E0B");
                adm.Margin = new Thickness(6, 0, 0, 0);
                tr.Children.Add(adm);
            }
            var etaB = MakeEtaBadge(IsDryRun ? 1 : s.EstimatedSeconds);
            etaB.Margin = new Thickness(6, 0, 0, 0);
            tr.Children.Add(etaB);
            info.Children.Add(tr);
            info.Children.Add(new TextBlock { Text = s.Summary, FontSize = 11.7, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) });
            info.Children.Add(new TextBlock { Text = $"Safety Guard: {s.SafetyNote}", FontSize = 11, Foreground = BrushHex("#6EE7B7"), TextWrapping = TextWrapping.Wrap });
            if (lastRes is not null)
            {
                var lColor = lastRes.Skipped ? "#FBBF24" : (lastRes.Succeeded ? "#38BDF8" : "#F87171");
                info.Children.Add(new TextBlock
                {
                    Text = $"Last Run ({(lastRes.WasDryRun ? "Dry-Run" : (lastRes.Skipped ? "Skipped" : "Live"))}): {lastRes.Summary}",
                    FontSize = 11.1, FontWeight = FontWeights.SemiBold, Foreground = BrushHex(lColor), Margin = new Thickness(0, 3, 0, 0)
                });
            }
            Grid.SetColumn(info, 2); g.Children.Add(info);
            PageHost.Children.Add(MakeCard(g, margin: new Thickness(0, 0, 0, 8)));
        }

        // 3. TOP MEMORY CONSUMERS & SELECTIVE TRIM TABLE
        var procCard = new StackPanel();
        var procTop = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        var pBtns = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var pCount = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 4) };
        var procRows = new ObservableCollection<SelectableRamProcessRow>();
        void UpdateProcCounter()
        {
            var sel = procRows.Where(r => r.IsSelected).ToList();
            pCount.Text = $"Selected: {sel.Count} / {procRows.Count} shown ({sel.Sum(x => x.WorkingSetMb):N1} MB working set)";
        }

        pBtns.Children.Add(MakeBtn(IsDryRun ? "Preview Trim Selected" : "Trim Selected Processes (LIVE)", async (_, _) =>
        {
            var pids = _selectedRamPids.ToList();
            if (pids.Count == 0) { System.Windows.MessageBox.Show("Select one or more trimmable processes first (or click 'Select All Trimmable').", "RAM Cleaner", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Process Working Set Trim" : "Trimming Selected Process Working Sets", async ct =>
            {
                var r = _wsoc.RamCleaner.TrimSelectedProcesses(pids, IsDryRun, _ramSkipForeground);
                _ramSnapshot = _wsoc.RamCleaner.CaptureSnapshot();
                _ramProcesses = _wsoc.RamCleaner.ListTopProcesses(60, _ramSkipForeground);
                _lastRamBanner = $"{(IsDryRun ? "Dry-Run: Would trim" : "Trimmed")} {r.Trimmed} process(es) (~{r.FreedMb:N1} MB {(IsDryRun ? "est." : "working set released")}, {r.Skipped} protected/inaccessible skipped).";
                _lastRamBannerWarn = IsDryRun;
                _sound.PlaySuccess();
                await Task.CompletedTask;
                RenderCurrentPage();
            }, estimatedSeconds: 3);
        }, IsDryRun ? "PrimaryButton" : "WarnButton", new Thickness(0, 0, 6, 4)));
        pBtns.Children.Add(MakeBtn("Select All Trimmable", (_, _) =>
        {
            foreach (var r in procRows) r.IsSelected = !r.IsProtected;
            UpdateProcCounter();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4)));
        pBtns.Children.Add(MakeBtn("Deselect All", (_, _) =>
        {
            _selectedRamPids.Clear();
            foreach (var r in procRows) r.IsSelected = false;
            UpdateProcCounter();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4)));
        pBtns.Children.Add(pCount);
        procTop.Children.Add(pBtns);

        var sStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        sStack.Children.Add(new TextBlock { Text = "Filter:", FontSize = 11.4, Foreground = BrushHex("#94A3B8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var pSearch = new System.Windows.Controls.TextBox { Style = (Style)FindResource("DarkTextBox"), Width = 180, Text = _ramProcessSearch };
        sStack.Children.Add(pSearch);
        procTop.Children.Add(sStack);
        procCard.Children.Add(procTop);

        void PopulateProcs()
        {
            procRows.Clear();
            var q = pSearch.Text.Trim();
            _ramProcessSearch = q;
            foreach (var p in _ramProcesses.Where(x => string.IsNullOrEmpty(q) || x.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || x.Pid.ToString().Contains(q, StringComparison.Ordinal)))
            {
                var row = new SelectableRamProcessRow(p, _selectedRamPids.Contains(p.Pid), (pid, sel) =>
                {
                    if (sel) _selectedRamPids.Add(pid);
                    else _selectedRamPids.Remove(pid);
                });
                row.PropertyChanged += (_, _) => UpdateProcCounter();
                procRows.Add(row);
            }
            UpdateProcCounter();
        }
        pSearch.TextChanged += (_, _) => PopulateProcs();
        PopulateProcs();

        var dg = new DataGrid { Height = 340, ItemsSource = procRows, IsReadOnly = false };
        dg.Columns.Add(new DataGridCheckBoxColumn { Header = "Sel", Binding = new System.Windows.Data.Binding("IsSelected") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged }, Width = 42 });
        dg.Columns.Add(new DataGridTextColumn { Header = "PID", Binding = new System.Windows.Data.Binding("Pid"), Width = 68, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Process Name", Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1.4, DataGridLengthUnitType.Star), IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Working Set (MB)", Binding = new System.Windows.Data.Binding("WorkingSetMb"), Width = 115, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Private (MB)", Binding = new System.Windows.Data.Binding("PrivateMb"), Width = 100, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Status / Guard", Binding = new System.Windows.Data.Binding("ProtectionReason"), Width = new DataGridLength(1.5, DataGridLengthUnitType.Star), IsReadOnly = true });
        procCard.Children.Add(dg);

        PageHost.Children.Add(MakeSectionHeader("Top Memory Consumers (Safe Selective Trim)", "Protected OS, Defender, Anti-Cheat & Foreground App Guarded"));
        PageHost.Children.Add(MakeCard(procCard));

        // 4. HONEST WINDOWS MEMORY INTERNALS NOTE
        var note = new StackPanel();
        note.Children.Add(MakeSectionHeader("Why WSOC RAM Cleaner Is 100% Safe (Zero Myths)"));
        note.Children.Add(new TextBlock
        {
            Text = "• Uses official Windows Memory Manager APIs (GlobalMemoryStatusEx, GetPerformanceInfo, EmptyWorkingSet, NtSetSystemInformation classes 80 & 130) — the exact same kernel primitives used by Microsoft Sysinternals RAMMap.\n" +
                   "• NEVER runs fake 'memory-filling' loops (which thrash SSD pagefiles and crash apps), NEVER terminates background processes silently, and NEVER disables Windows Memory Compression or Pagefile.\n" +
                   "• Remember: Free RAM is unused RAM — Windows intentionally caches files in Standby memory. Use RAM-01..05 for zero-stutter everyday hygiene, and opt into RAM-06/07 right before heavy games, VMs, or local AI workloads.",
            FontSize = 11.7, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, LineHeight = 19
        });
        PageHost.Children.Add(MakeCard(note));
    }

    private void UpdateRamPageLiveMetrics()
    {
        var snap = _wsoc.RamCleaner.CaptureSnapshot();
        _ramSnapshot = snap;
        if (_ramPageGauge is not null)
        {
            _ramPageGauge.Value = (int)Math.Round(snap.UsedPercent);
            _ramPageGauge.AccentColor = snap.UsedPercent >= 82 ? "#EF4444" : (snap.UsedPercent >= 65 ? "#F59E0B" : "#10B981");
        }
        if (_ramLiveUsedText is not null) _ramLiveUsedText.Text = $"{snap.UsedPhysMb / 1024d:N2} / {snap.TotalPhysMb / 1024d:N1} GB";
        if (_ramLiveAvailText is not null) _ramLiveAvailText.Text = $"{snap.AvailablePhysMb / 1024d:N2} GB";
        if (_ramLiveCacheText is not null) _ramLiveCacheText.Text = $"{snap.SystemCacheMb:N0} MB";
        if (_ramLiveCommitText is not null)
        {
            var cPct = snap.CommitLimitMb > 0 ? (snap.CommitTotalMb / snap.CommitLimitMb) * 100.0 : 0;
            _ramLiveCommitText.Text = $"{snap.CommitTotalMb / 1024d:N1}/{snap.CommitLimitMb / 1024d:N1} GB ({cPct:N0}%)";
        }
        if (_ramLivePoolsText is not null)
            _ramLivePoolsText.Text = $"Kernel Paged Pool: {snap.KernelPagedMb:N0} MB  •  Non-Paged Pool: {snap.KernelNonPagedMb:N0} MB  •  Processes: {snap.ProcessCount:N0}  •  Threads: {snap.ThreadCount:N0}  •  Handles: {snap.HandleCount:N0}";
    }

    private async Task CheckOptInRamAutoCleanAsync(double liveUsedPct)
    {
        if (!_ramAutoCleanEnabled || _ramAutoCleanRunning || IsDryRun || _isScanning) return;
        if (liveUsedPct < _ramAutoCleanThreshold) return;
        if ((DateTime.UtcNow - _ramLastAutoCleanUtc).TotalSeconds < 60) return;

        _ramAutoCleanRunning = true;
        _ramLastAutoCleanUtc = DateTime.UtcNow;
        try
        {
            var safeIds = RamCleanerService.Strategies.Where(s => s.DefaultSelected).Select(s => s.Id).ToList();
            var r = await _wsoc.RamCleaner.OptimizeAsync(safeIds, dryRun: false, skipForeground: _ramSkipForeground);
            _lastRamResult = r;
            _ramSnapshot = r.After;
            _lastRamBanner = $"Opt-In Auto-Clean triggered at {liveUsedPct:N1}% RAM — freed {r.FreedPhysMb:N1} MB ({r.After.UsedPercent:N1}% used).";
            _lastRamBannerWarn = false;
            if (_currentPage == "RamCleaner") RenderCurrentPage();
        }
        finally
        {
            _ramAutoCleanRunning = false;
        }
    }

    private static TextBlock MakeRamStatValue(string text, string hex) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = BrushHex(hex), TextTrimming = TextTrimming.CharacterEllipsis
    };

    private static Border MakeRamStatBox(string label, TextBlock valueBlock, Thickness margin) => new()
    {
        Background = BrushHex("#09162B"), BorderBrush = BrushHex("#1E3A5F"), BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9), Padding = new Thickness(11, 8, 11, 8), Margin = margin,
        Child = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = label, FontSize = 9.3, FontWeight = FontWeights.Bold, Foreground = BrushHex("#64748B"), Margin = new Thickness(0, 0, 0, 2) },
                valueBlock
            }
        }
    };

    private sealed class SelectableRamProcessRow : INotifyPropertyChanged
    {
        private bool _isSelected;
        private readonly Action<int, bool> _onChanged;

        public SelectableRamProcessRow(RamProcessEntry item, bool selected, Action<int, bool> onChanged)
        {
            Item = item;
            _isSelected = selected && !item.IsProtected;
            _onChanged = onChanged;
        }

        public RamProcessEntry Item { get; }
        public int Pid => Item.Pid;
        public string Name => Item.Name;
        public double WorkingSetMb => Item.WorkingSetMb;
        public double PrivateMb => Item.PrivateMb;
        public bool IsProtected => Item.IsProtected;
        public string ProtectionReason => Item.ProtectionReason;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                var next = value && !Item.IsProtected;
                if (_isSelected == next) return;
                _isSelected = next;
                _onChanged(Item.Pid, _isSelected);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
