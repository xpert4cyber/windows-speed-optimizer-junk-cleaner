using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;

namespace Wsoc.App;

public partial class MainWindow
{
    private string _logsSearch = "";
    private string _logsFilter = "All"; // All, Enabled, Disabled, Oversized, Core Windows, Classic, Third-Party
    private string _logsTab = "EventLogs"; // EventLogs, DiskLogs
    private readonly HashSet<string> _selectedEventLogNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _selectedDiskLogPaths = new(StringComparer.OrdinalIgnoreCase);
    private EnterpriseLoggingStatus? _entLogStatus;
    private EnterpriseLoggingResult? _lastEntLogResult;
    private bool _entAutoOpAdmin = true;
    private bool _entInstallSysmon;
    private bool _entRetentionMode;
    private bool _entCompactSizing;
    private bool _entStatusLoading;

    private void BuildLogsManagerView()
    {
        if (_entLogStatus is null && !_entStatusLoading)
        {
            _entStatusLoading = true;
            _ = Task.Run(async () =>
            {
                try
                {
                    var st = await _wsoc.EnterpriseLogging.InspectStatusAsync();
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        _entLogStatus = st;
                        _entStatusLoading = false;
                        if (_snapshot?.Drives.Any(d => d.IsLowSpace) == true)
                            _entCompactSizing = true;
                        if (_currentPage == "Logs") RenderCurrentPage();
                    });
                }
                catch
                {
                    _entStatusLoading = false;
                }
            });
        }

        var topCard = new StackPanel();
        var btns = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        btns.Children.Add(MakeBtn("Scan All Windows & 3rd-Party Logs (~10s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Scanning Windows & 3rd-Party Logs", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(20, "Enumerating ALL Windows Event Log channels & disk log files..."));
                _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                PruneStaleLogSelections();
                prog.Report(new TaskProgressReport(100, $"Found {_logsSummary.TotalEventLogs} event logs + {_logsSummary.ThirdPartyLogFiles.Count} disk logs."));
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: 10);
        }, "PrimaryButton"));
        btns.Children.Add(MakeBtn("Event Logs View", (_, _) => { _logsTab = "EventLogs"; RenderCurrentPage(); },
            _logsTab == "EventLogs" ? "WarnButton" : "SecondaryButton"));
        btns.Children.Add(MakeBtn(_deepScan is not null ? $"All Drives & App Logs ({_deepScan.AllAppAndOsLogs.Count:N0})" : "All Drives & App Logs", (_, _) => { _logsTab = "DiskLogs"; RenderCurrentPage(); },
            _logsTab == "DiskLogs" ? "WarnButton" : "SecondaryButton"));
        var expCsvBtn = MakeBtn("Export Inventory (CSV)", async (_, _) =>
        {
            if (_logsSummary is null) return;
            var sfd = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Windows & Third-Party Logs Inventory",
                FileName = $"WSOC_Logs_{Environment.MachineName}_{DateTime.Now:yyyyMMdd}.csv",
                Filter = "CSV (*.csv)|*.csv"
            };
            if (sfd.ShowDialog() != true) return;
            await WindowsLogsService.ExportLogsCsvAsync(_logsSummary, sfd.FileName);
            _sound.PlaySuccess();
            _lastLogsBanner = $"Exported full logs inventory CSV -> {sfd.FileName}";
            _lastLogsBannerWarn = false;
            RenderCurrentPage();
        });
        expCsvBtn.IsEnabled = _logsSummary is not null;
        btns.Children.Add(expCsvBtn);
        topCard.Children.Add(btns);

        var statRow = new WrapPanel();
        void PopulateStatPills()
        {
            statRow.Children.Clear();
            if (_logsSummary is null) return;
            var protCount = _logsSummary.EventLogs.Count(l => l.IsCriticalCore);
            var classicCount = _logsSummary.EventLogs.Count(l => l.IsClassicLog && !l.IsCriticalCore);
            statRow.Children.Add(MakeBadge($"TOTAL CHANNELS: {_logsSummary.TotalEventLogs}", "#0B2440", "#7DD3FC"));
            statRow.Children.Add(new Border { Width = 7 });
            statRow.Children.Add(MakeBadge($"ENABLED: {_logsSummary.EnabledEventLogs}", "#082C22", "#34D399"));
            statRow.Children.Add(new Border { Width = 7 });
            statRow.Children.Add(MakeBadge($"DISABLED: {_logsSummary.DisabledEventLogs}", "#1E293B", "#94A3B8"));
            statRow.Children.Add(new Border { Width = 7 });
            statRow.Children.Add(MakeBadge($"CORE PROTECTED: {protCount}", "#2D1E08", "#FBBF24", "#F59E0B"));
            if (classicCount > 0)
            {
                statRow.Children.Add(new Border { Width = 7 });
                statRow.Children.Add(MakeBadge($"CLASSIC (CLEAR-ONLY): {classicCount}", "#1E293B", "#CBD5E1", "#64748B"));
            }
            statRow.Children.Add(new Border { Width = 7 });
            statRow.Children.Add(MakeBadge($"EVENT LOG SIZE: {_logsSummary.TotalEventLogMb:N1} MB", "#0B2440", "#38BDF8"));
            statRow.Children.Add(new Border { Width = 7 });
            statRow.Children.Add(MakeBadge($"DISK LOG FILES: {_logsSummary.ThirdPartyLogFiles.Count} ({_logsSummary.TotalDiskLogFilesMb:N1} MB)", "#2D1E08", "#FBBF24"));
        }
        if (_logsSummary is not null)
        {
            PopulateStatPills();
            topCard.Children.Add(statRow);
        }
        PageHost.Children.Add(MakeCard(topCard));

        if (!string.IsNullOrWhiteSpace(_lastLogsBanner))
        {
            PageHost.Children.Add(MakeInfoBanner(
                _lastLogsBanner,
                _lastLogsBannerWarn ? "#2D1E08" : "#082C22",
                _lastLogsBannerWarn ? "#F59E0B" : "#10B981",
                _lastLogsBannerWarn ? "#FDE68A" : "#A7F3D0"));
        }

        // SINGLE-CLICK ENTERPRISE DFIR / SOC LOGGING TOGGLE CARD (available immediately, even before full scan!)
        BuildEnterpriseLoggingToggleCard();

        if (_logsSummary is null)
        {
            PageHost.Children.Add(MakeInfoBanner("Click 'Scan All Windows & 3rd-Party Logs' to view EVERY enabled and disabled Windows Event Log channel (no 150-row cap — full virtualized list), toggle channels On/Off safely, run Clean All Logs / Disable All Logs (with automatic core-log protection & rollback snapshot), and clean OS + third-party .log / .etl / .dmp files."));
            return;
        }

        // DEDICATED BULK SAFE ACTIONS CARD (Clean All Logs + Disable All Logs + Re-enable Saved Logs + Live Mode hint!)
        var populatedNonCore = _logsSummary.EventLogs.Where(l => !l.IsCriticalCore && (l.RecordCount > 0 || l.SizeMb >= 0.07)).ToList();
        var enabledModernNonCore = _logsSummary.EventLogs.Where(l => l.IsEnabled && !l.IsCriticalCore && !l.IsClassicLog).ToList();
        var cleanAllEst = WindowsLogsService.EstimateOperationSeconds(populatedNonCore.Count, isClear: true);
        var disableAllEst = WindowsLogsService.EstimateOperationSeconds(enabledModernNonCore.Count, isClear: false);
        var latestBkp = _wsoc.LogsManager.GetLatestEnabledLogsBackupPath();

        var bulkGrid = new StackPanel();
        var bulkHdr = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        bulkHdr.Children.Add(new TextBlock { Text = "Bulk Safe Log Operations", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 10, 0) });
        bulkHdr.Children.Add(MakeBadge("CRITICAL CORE LOGS PROTECTED", "#082C22", "#34D399", "#10B981"));
        bulkHdr.Children.Add(new Border { Width = 8 });
        bulkHdr.Children.Add(IsDryRun
            ? MakeBadge("DRY-RUN PREVIEW MODE (NO CHANGES)", "#2D1E08", "#FBBF24", "#F59E0B")
            : MakeBadge("LIVE APPLY ACTIVE", "#082C22", "#6EE7B7", "#10B981"));
        bulkGrid.Children.Add(bulkHdr);

        bulkGrid.Children.Add(new TextBlock
        {
            Text = "Security, System, Application, Setup, Windows Defender, PowerShell & Sysmon logs stay protected by default. Classic Windows logs (clear-only) cannot be disabled by Windows itself. Disabling saves a rollback snapshot automatically.",
            FontSize = 11.4, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8)
        });

        if (IsDryRun)
        {
            var modeHint = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
            modeHint.Children.Add(new TextBlock
            {
                Text = "DRY-RUN SAFE is ON — actions below will only preview without changing logs.  ",
                FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#FDE68A"), VerticalAlignment = VerticalAlignment.Center
            });
            var switchLiveBtn = MakeBtn("Switch to LIVE APPLY", (_, _) =>
            {
                GlobalDryRunCheck.IsChecked = false;
            }, "WarnButton", new Thickness(0));
            switchLiveBtn.Padding = new Thickness(10, 4, 10, 4);
            switchLiveBtn.FontSize = 11.2;
            modeHint.Children.Add(switchLiveBtn);
            bulkGrid.Children.Add(modeHint);
        }

        var bulkBtns = new WrapPanel();
        var cleanAllLabel = IsDryRun
            ? "Clean All Logs — Preview (~3s)"
            : $"Clean All Logs ({populatedNonCore.Count} logs • {TimeEstimateHelper.FormatCompactEstimate(cleanAllEst)})";
        bulkBtns.Children.Add(MakeBtn(cleanAllLabel, async (_, _) =>
        {
            var mb = populatedNonCore.Sum(l => l.SizeMb);
            if (!IsDryRun)
            {
                var ok = System.Windows.MessageBox.Show(
                    $"Clean ALL non-critical populated Windows Event Logs?\n\n" +
                    $"• Eligible channels: {populatedNonCore.Count} (~{mb:N1} MB)\n" +
                    $"• Protected & SKIPPED: Security, System, Application, Setup, Windows Defender, PowerShell, Sysmon\n" +
                    $"• Note: Administrator rights are required for live log clearing.\n\nProceed safely?",
                    "Confirm Clean All Logs (Safe Mode)", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (ok != MessageBoxResult.Yes) return;
            }
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Clean All Logs" : "Cleaning All Non-Critical Logs", async (ct, prog) =>
            {
                var res = await _wsoc.LogsManager.CleanAllLogsAsync(
                    _logsSummary.EventLogs, includeOnlyPopulated: true, includeProtectedNonSecurity: false,
                    dryRun: IsDryRun, progress: prog, ct: ct);
                _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to clear logs for real." : "");
                _lastLogsBannerWarn = IsDryRun || (res.FailedCount > 0 && res.SucceededCount == 0);
                if (!IsDryRun)
                {
                    prog.Report(new TaskProgressReport(96, "Refreshing log counts..."));
                    _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                }
                if (_lastLogsBannerWarn && !IsDryRun) _sound.PlayWarning(); else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 3 : cleanAllEst);
        }, IsDryRun ? "PrimaryButton" : "WarnButton"));

        var disableAllLabel = IsDryRun
            ? "Disable All Logs — Preview (~3s)"
            : $"Disable All Logs ({enabledModernNonCore.Count} channels • {TimeEstimateHelper.FormatCompactEstimate(disableAllEst)})";
        bulkBtns.Children.Add(MakeBtn(disableAllLabel, async (_, _) =>
        {
            if (!IsDryRun)
            {
                var ok = System.Windows.MessageBox.Show(
                    $"Disable ALL non-critical modern Windows Event Log channels?\n\n" +
                    $"• Will disable: {enabledModernNonCore.Count} non-core enabled channel(s)\n" +
                    $"• Protected & KEPT ENABLED: Security, System, Application, Setup, Windows Defender, PowerShell, Sysmon\n" +
                    $"• Classic Windows logs (clear-only) cannot be disabled by Windows and will be skipped safely.\n" +
                    $"• Automatic Backup: WSOC saves your active list first so you can click 'Re-enable Saved Logs' anytime.\n\nProceed?",
                    "Confirm Disable All Logs (Reversible)", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (ok != MessageBoxResult.Yes) return;
            }
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Disable All Logs" : "Disabling Non-Critical Event Logs", async (ct, prog) =>
            {
                var res = await _wsoc.LogsManager.SetBatchEventLogsEnabledAsync(
                    _logsSummary.EventLogs, enable: false, skipCriticalWhenDisabling: true,
                    saveBackupBeforeDisable: true, dryRun: IsDryRun, progress: prog, ct: ct);
                _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to disable logs for real." : "");
                _lastLogsBannerWarn = IsDryRun || (res.FailedCount > 0 && res.SucceededCount == 0);
                if (!IsDryRun)
                {
                    prog.Report(new TaskProgressReport(96, "Refreshing log states..."));
                    _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                }
                if (_lastLogsBannerWarn && !IsDryRun) _sound.PlayWarning(); else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 3 : disableAllEst);
        }, "DangerButton"));

        var restoreBtn = MakeBtn(latestBkp is not null ? "Re-enable Saved Logs (Rollback)" : "Re-enable Saved Logs (No Backup Yet)", async (_, _) =>
        {
            if (latestBkp is null) return;
            _sound.PlayScanStart();
            await RunBusyAsync("Restoring Previously Active Event Logs", async (ct, prog) =>
            {
                var res = await _wsoc.LogsManager.RestoreEnabledLogStatesAsync(latestBkp, IsDryRun, prog, ct);
                _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to restore logs for real." : "");
                _lastLogsBannerWarn = IsDryRun || (res.FailedCount > 0 && res.SucceededCount == 0);
                if (!IsDryRun) _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                if (_lastLogsBannerWarn && !IsDryRun) _sound.PlayWarning(); else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 2 : 18);
        }, "SecondaryButton", new Thickness(0));
        restoreBtn.IsEnabled = latestBkp is not null;
        bulkBtns.Children.Add(restoreBtn);
        bulkGrid.Children.Add(bulkBtns);
        PageHost.Children.Add(MakeCard(bulkGrid));

        if (_logsTab == "DiskLogs")
        {
            BuildDiskLogsSubView();
            return;
        }

        // Filter & Search bar
        var filterRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var f in new[] { "All", "Enabled", "Disabled", "Oversized", "Core Windows", "Classic", "Third-Party" })
        {
            var fc = f;
            var label = f == "Oversized" ? "Oversized (>=10MB)" : f == "Classic" ? "Classic (Clear-Only)" : f;
            var btn = MakeBtn(label, (_, _) => { _logsFilter = fc; RenderCurrentPage(); },
                _logsFilter == f ? "PrimaryButton" : "SecondaryButton", new Thickness(0, 0, 6, 4));
            btn.Padding = new Thickness(10, 5, 10, 5);
            btn.FontSize = 11.4;
            chips.Children.Add(btn);
        }
        filterRow.Children.Add(chips);

        var searchStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        searchStack.Children.Add(new TextBlock { Text = "Search:", FontSize = 11.5, Foreground = BrushHex("#94A3B8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var searchBox = new System.Windows.Controls.TextBox { Style = (Style)FindResource("DarkTextBox"), Width = 220, Text = _logsSearch, ToolTip = "Filter ALL Event Log names or categories instantly..." };
        searchStack.Children.Add(searchBox);
        filterRow.Children.Add(searchStack);
        PageHost.Children.Add(filterRow);

        var selStatusText = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 4) };
        var countHeader = MakeSectionHeader("Showing all Windows Event Log channels");
        var rowCollection = new ObservableCollection<SelectableEventLogRow>();

        void UpdateSelectionCounter()
        {
            var visSel = rowCollection.Count(r => r.IsSelected);
            var est = IsDryRun ? 2 : WindowsLogsService.EstimateOperationSeconds(Math.Max(1, _selectedEventLogNames.Count), isClear: false);
            selStatusText.Text = _selectedEventLogNames.Count == 0
                ? $"Selected: 0 / {rowCollection.Count} shown"
                : $"Selected: {_selectedEventLogNames.Count} ({visSel}/{rowCollection.Count} shown) • Est. {TimeEstimateHelper.FormatCompactEstimate(est)}";
        }

        // Universal Select All / Deselect All + Selected Batch Actions bar (clearly indicates Preview vs Live!)
        var selBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        var bSelAll = MakeBtn("Select All", (_, _) =>
        {
            foreach (var r in rowCollection)
            {
                _selectedEventLogNames.Add(r.LogName);
                r.SetSelectedSilent(true);
            }
            UpdateSelectionCounter();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        bSelAll.Padding = new Thickness(10, 5, 10, 5); bSelAll.FontSize = 11.3;

        var bDeselAll = MakeBtn("Deselect All", (_, _) =>
        {
            _selectedEventLogNames.Clear();
            foreach (var r in rowCollection) r.SetSelectedSilent(false);
            UpdateSelectionCounter();
        }, "SecondaryButton", new Thickness(0, 0, 8, 4));
        bDeselAll.Padding = new Thickness(10, 5, 10, 5); bDeselAll.FontSize = 11.3;

        var bCleanSel = MakeBtn(IsDryRun ? "Clean Selected (Preview)" : "Clean Selected", async (_, _) =>
        {
            var targets = _logsSummary.EventLogs.Where(l => _selectedEventLogNames.Contains(l.LogName)).ToList();
            if (targets.Count == 0) { System.Windows.MessageBox.Show("Select one or more Event Logs using the checkboxes first (or click 'Select All').", "No Logs Selected", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var est = WindowsLogsService.EstimateOperationSeconds(targets.Count, isClear: true);
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Clean Selected Logs" : "Cleaning Selected Event Logs", async (ct, prog) =>
            {
                var res = await _wsoc.LogsManager.CleanAllLogsAsync(targets, includeOnlyPopulated: false, includeProtectedNonSecurity: false, dryRun: IsDryRun, progress: prog, ct: ct);
                _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to clear logs for real." : "");
                _lastLogsBannerWarn = IsDryRun || (res.FailedCount > 0 && res.SucceededCount == 0);
                if (!IsDryRun) _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                if (_lastLogsBannerWarn && !IsDryRun) _sound.PlayWarning(); else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 2 : est);
        }, "PrimaryButton", new Thickness(0, 0, 6, 4));
        bCleanSel.Padding = new Thickness(11, 5, 11, 5); bCleanSel.FontSize = 11.3;

        var bDisSel = MakeBtn(IsDryRun ? "Disable Selected (Preview)" : "Disable Selected", async (_, _) =>
        {
            var targets = _logsSummary.EventLogs.Where(l => _selectedEventLogNames.Contains(l.LogName)).ToList();
            if (targets.Count == 0) { System.Windows.MessageBox.Show("Select one or more Event Logs first (or click 'Select All').", "No Logs Selected", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var modernEnabled = targets.Count(t => t.IsEnabled && !t.IsCriticalCore && !t.IsClassicLog);
            var protCnt = targets.Count(t => t.IsCriticalCore);
            var classicCnt = targets.Count(t => t.IsClassicLog && !t.IsCriticalCore);
            if (!IsDryRun)
            {
                var c = System.Windows.MessageBox.Show(
                    $"Disable {modernEnabled} eligible Event Log channel(s) out of {targets.Count} selected?\n\n" +
                    $"• Critical core logs kept enabled: {protCnt}\n" +
                    $"• Classic Windows logs (clear-only, skipped): {classicCnt}\n" +
                    $"• Automatic rollback snapshot will be saved first.\n\nProceed?",
                    "Confirm Disable Selected Logs", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (c != MessageBoxResult.Yes) return;
            }
            var est = WindowsLogsService.EstimateOperationSeconds(targets.Count, isClear: false);
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Disable Selected Logs" : "Disabling Selected Event Logs", async (ct, prog) =>
            {
                var res = await _wsoc.LogsManager.SetBatchEventLogsEnabledAsync(targets, enable: false, skipCriticalWhenDisabling: true, saveBackupBeforeDisable: true, dryRun: IsDryRun, progress: prog, ct: ct);
                _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to disable logs for real." : "");
                _lastLogsBannerWarn = IsDryRun || (res.FailedCount > 0 && res.SucceededCount == 0);
                if (!IsDryRun) _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                if (_lastLogsBannerWarn && !IsDryRun) _sound.PlayWarning(); else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 2 : est);
        }, "WarnButton", new Thickness(0, 0, 6, 4));
        bDisSel.Padding = new Thickness(11, 5, 11, 5); bDisSel.FontSize = 11.3;

        var bEnSel = MakeBtn(IsDryRun ? "Enable Selected (Preview)" : "Enable Selected", async (_, _) =>
        {
            var targets = _logsSummary.EventLogs.Where(l => _selectedEventLogNames.Contains(l.LogName)).ToList();
            if (targets.Count == 0) { System.Windows.MessageBox.Show("Select one or more Event Logs first (or click 'Select All').", "No Logs Selected", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            var est = WindowsLogsService.EstimateOperationSeconds(targets.Count, isClear: false);
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Enable Selected Logs" : "Enabling Selected Event Logs", async (ct, prog) =>
            {
                var res = await _wsoc.LogsManager.SetBatchEventLogsEnabledAsync(targets, enable: true, skipCriticalWhenDisabling: false, saveBackupBeforeDisable: false, dryRun: IsDryRun, progress: prog, ct: ct);
                _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to enable logs for real." : "");
                _lastLogsBannerWarn = IsDryRun || (res.FailedCount > 0 && res.SucceededCount == 0);
                if (!IsDryRun) _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                if (_lastLogsBannerWarn && !IsDryRun) _sound.PlayWarning(); else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 2 : est);
        }, "SecondaryButton", new Thickness(0, 0, 4, 4));
        bEnSel.Padding = new Thickness(11, 5, 11, 5); bEnSel.FontSize = 11.3;

        selBar.Children.Add(bSelAll);
        selBar.Children.Add(bDeselAll);
        selBar.Children.Add(bCleanSel);
        selBar.Children.Add(bDisSel);
        selBar.Children.Add(bEnSel);
        selBar.Children.Add(selStatusText);
        PageHost.Children.Add(selBar);
        PageHost.Children.Add(countHeader);

        // ZERO-CAP VIRTUALIZED ListBox (shows ALL 492+ matching Event Logs smoothly at 60 FPS!)
        var listBox = new System.Windows.Controls.ListBox
        {
            Height = 520,
            Background = System.Windows.Media.Brushes.Transparent,
            BorderThickness = new Thickness(0),
            ItemsSource = rowCollection,
            ItemTemplate = (DataTemplate)FindResource("EventLogRowTemplate"),
            ItemContainerStyle = (Style)FindResource("EventLogListBoxItemStyle"),
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch
        };
        VirtualizingPanel.SetIsVirtualizing(listBox, true);
        VirtualizingPanel.SetVirtualizationMode(listBox, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(listBox, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(listBox, ScrollBarVisibility.Disabled);

        // Single delegated handler works cleanly with virtualized/recycled containers and preserves scroll position!
        listBox.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(async (_, e) =>
        {
            if (e.OriginalSource is not FrameworkElement fe || fe.DataContext is not SelectableEventLogRow row) return;

            if (fe is System.Windows.Controls.CheckBox tog && Equals(fe.Tag, "ToggleLog"))
            {
                var targetEnable = tog.IsChecked == true;
                if (!targetEnable && row.IsCriticalCore)
                {
                    var confirm = System.Windows.MessageBox.Show(
                        $"'{row.LogName}' is a CRITICAL Windows security/system audit log!\nDisabling it weakens diagnostics and SOC forensics.\n\nAre you sure you want to disable it?",
                        "Critical Log Safety Guard", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (confirm != MessageBoxResult.Yes) { tog.IsChecked = true; return; }
                }
                if (!targetEnable && row.IsClassicLog && !row.IsCriticalCore)
                {
                    tog.IsChecked = true;
                    _sound.PlayWarning();
                    System.Windows.MessageBox.Show(
                        $"'{row.LogName}' is a Classic Windows Event Log.\nWindows does not allow disabling Classic logs via wevtutil — use 'Clear' instead.",
                        "Classic Event Log", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                var r = await _wsoc.LogsManager.SetEventLogEnabledAsync(row.LogName, targetEnable);
                if (!r.Succeeded)
                {
                    tog.IsChecked = !targetEnable;
                    _sound.PlayWarning();
                    System.Windows.MessageBox.Show(r.Message, "Windows Logs Manager", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    _sound.PlayToggle(targetEnable);
                    row.SetEnabled(targetEnable);
                    if (_logsSummary is not null)
                    {
                        var updated = _logsSummary.EventLogs.Select(l => l.LogName.Equals(row.LogName, StringComparison.OrdinalIgnoreCase)
                            ? l with { IsEnabled = targetEnable } : l).ToList();
                        _logsSummary = _logsSummary with
                        {
                            EventLogs = updated,
                            EnabledEventLogs = updated.Count(l => l.IsEnabled),
                            DisabledEventLogs = updated.Count(l => !l.IsEnabled)
                        };
                        PopulateStatPills();
                    }
                }
            }
            else if (fe is System.Windows.Controls.Button && Equals(fe.Tag, "ClearLog"))
            {
                if (row.LogName.Equals("Security", StringComparison.OrdinalIgnoreCase))
                {
                    var ok = System.Windows.MessageBox.Show("Clearing the Windows Security audit log removes forensic evidence.\nContinue?", "Security Log Warning", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (ok != MessageBoxResult.Yes) return;
                }
                var r = await _wsoc.LogsManager.ClearEventLogAsync(row.LogName);
                if (r.Succeeded)
                {
                    _sound.PlaySuccess();
                    row.MarkCleared();
                    if (_logsSummary is not null)
                    {
                        var updated = _logsSummary.EventLogs.Select(l => l.LogName.Equals(row.LogName, StringComparison.OrdinalIgnoreCase)
                            ? l with { RecordCount = 0, SizeMb = 0.07 } : l).ToList();
                        _logsSummary = _logsSummary with
                        {
                            EventLogs = updated,
                            TotalEventLogMb = Math.Round(updated.Sum(l => l.SizeMb), 2),
                            OversizedEventLogCount = updated.Count(l => l.SizeMb >= 10.0)
                        };
                        PopulateStatPills();
                    }
                }
                else
                {
                    _sound.PlayWarning();
                    System.Windows.MessageBox.Show(r.Message, "Clear Log", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }));

        void PopulateList()
        {
            rowCollection.Clear();
            var q = searchBox.Text.Trim();
            _logsSearch = q;
            var matches = _logsSummary.EventLogs.Where(l =>
            {
                var catOk = _logsFilter switch
                {
                    "Enabled" => l.IsEnabled,
                    "Disabled" => !l.IsEnabled,
                    "Oversized" => l.SizeMb >= 10.0,
                    "Core Windows" => l.Category == "Core Windows",
                    "Classic" => l.IsClassicLog,
                    "Third-Party" => l.Category is "Third-Party / Custom" or "Microsoft App",
                    _ => true
                };
                if (!catOk) return false;
                return string.IsNullOrWhiteSpace(q) || l.LogName.Contains(q, StringComparison.OrdinalIgnoreCase) || l.Category.Contains(q, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            foreach (var log in matches)
            {
                var row = new SelectableEventLogRow(log, _selectedEventLogNames.Contains(log.LogName), (name, selected) =>
                {
                    if (selected) _selectedEventLogNames.Add(name);
                    else _selectedEventLogNames.Remove(name);
                    UpdateSelectionCounter();
                });
                rowCollection.Add(row);
            }

            countHeader.Text = $"Showing ALL {matches.Count} matching Windows Event Log channel(s) (Virtualized • No Cap • Row Toggle/Clear applies immediately)";
            UpdateSelectionCounter();
        }

        searchBox.TextChanged += (_, _) => PopulateList();
        PopulateList();
        PageHost.Children.Add(listBox);
    }

    private void BuildDiskLogsSubView()
    {
        if (_logsSummary is null) return;
        var usingDeep = _deepScan is not null;
        var sourceList = usingDeep ? _deepScan!.AllAppAndOsLogs : _logsSummary.ThirdPartyLogFiles;

        // Deep All-Drive Scan Banner & Telemetry Strip
        var deepCard = new StackPanel();
        var dHdr = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        dHdr.Children.Add(MakeBtn(usingDeep ? "Re-Run Deep Scan ALL Drives & Apps" : "Deep Scan ALL Drives & Installed Apps (Uncapped)", async (_, _) =>
        {
            await RunDeepAllDriveScanInteractiveAsync();
        }, "PrimaryButton", new Thickness(0, 0, 8, 4)));
        if (usingDeep)
        {
            dHdr.Children.Add(MakeBtn("Export Deep Scan (CSV)", async (_, _) =>
            {
                var sfd = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export Full All-Drives Deep Scan CSV",
                    FileName = $"WSOC_DeepScan_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.csv",
                    Filter = "CSV (*.csv)|*.csv"
                };
                if (sfd.ShowDialog() != true) return;
                await DeepDriveScannerService.ExportDeepScanCsvAsync(_deepScan!, sfd.FileName);
                _sound.PlaySuccess();
                _lastLogsBanner = $"Exported full deep scan CSV ({_deepScan!.AllAppAndOsLogs.Count:N0} logs + {_deepScan.JunkCandidates.Count:N0} junk items) -> {sfd.FileName}";
                _lastLogsBannerWarn = false;
                RenderCurrentPage();
            }, "SecondaryButton", new Thickness(0, 0, 8, 4)));
        }
        deepCard.Children.Add(dHdr);

        if (usingDeep)
        {
            var ds = _deepScan!;
            var stats = new WrapPanel();
            stats.Children.Add(MakeBadge($"DRIVES: {string.Join(", ", ds.DrivesScanned.Select(d => d.TrimEnd('\\')))}", "#0B2440", "#7DD3FC"));
            stats.Children.Add(new Border { Width = 6 });
            stats.Children.Add(MakeBadge($"DIRS: {ds.DirectoriesScanned:N0}", "#0B2440", "#38BDF8"));
            stats.Children.Add(new Border { Width = 6 });
            stats.Children.Add(MakeBadge($"FILES: {ds.FilesInspected:N0}", "#0B2440", "#38BDF8"));
            stats.Children.Add(new Border { Width = 6 });
            stats.Children.Add(MakeBadge($"APPS WITH LOGS: {ds.DistinctAppsWithLogs:N0}", "#082C22", "#34D399"));
            stats.Children.Add(new Border { Width = 6 });
            stats.Children.Add(MakeBadge($"TOTAL LOGS: {ds.AllAppAndOsLogs.Count:N0} ({ds.TotalLogsMb:N1} MB)", "#2D1E08", "#FBBF24"));
            stats.Children.Add(new Border { Width = 6 });
            stats.Children.Add(MakeBadge($"SAFE: {ds.TotalSafeLogsMb:N1} MB", "#082C22", "#6EE7B7"));
            stats.Children.Add(new Border { Width = 6 });
            stats.Children.Add(MakeBadge($"ACL/CLOUD SKIP: {ds.InaccessibleOrSkipped + ds.ReparseOrCloudSkipped:N0}", "#1E293B", "#94A3B8"));
            deepCard.Children.Add(stats);
        }
        else
        {
            deepCard.Children.Add(new TextBlock
            {
                Text = "Currently showing the quick scan (up to 1,500 files, depth 2). Click 'Deep Scan ALL Drives & Installed Apps' to walk EVERY fixed drive and directory recursively — mapping every Windows log and installed software log with zero file-count cap.",
                FontSize = 11.4, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap
            });
        }
        PageHost.Children.Add(MakeCard(deepCard));

        if (_selectedDiskLogPaths.Count == 0 && !usingDeep)
        {
            foreach (var f in sourceList.Where(x => x.IsSafeToClean))
                _selectedDiskLogPaths.Add(f.FullPath);
        }

        // App filter & Safety chips & Search
        var fltRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        var chips = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        foreach (var f in new[] { "All", "Safe", "Protected" })
        {
            var fc = f;
            var btn = MakeBtn(f == "Protected" ? "Protected / Review" : f, (_, _) => { _deepLogsFilter = fc; RenderCurrentPage(); },
                _deepLogsFilter == f ? "PrimaryButton" : "SecondaryButton", new Thickness(0, 0, 6, 4));
            btn.Padding = new Thickness(10, 5, 10, 5); btn.FontSize = 11.3;
            chips.Children.Add(btn);
        }
        var appCombo = new System.Windows.Controls.ComboBox { Width = 210, Margin = new Thickness(6, 0, 8, 4) };
        appCombo.Items.Add("All Apps");
        foreach (var grp in sourceList.GroupBy(x => x.SourceApp, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Sum(x => x.SizeMb)).Take(80))
            appCombo.Items.Add(grp.Key);
        if (!appCombo.Items.Contains(_deepLogsAppFilter)) _deepLogsAppFilter = "All Apps";
        appCombo.SelectedItem = _deepLogsAppFilter;
        chips.Children.Add(appCombo);
        fltRow.Children.Add(chips);

        var searchStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        searchStack.Children.Add(new TextBlock { Text = "Search:", FontSize = 11.5, Foreground = BrushHex("#94A3B8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var searchBox = new System.Windows.Controls.TextBox { Style = (Style)FindResource("DarkTextBox"), Width = 200, Text = _deepLogsSearch };
        searchStack.Children.Add(searchBox);
        fltRow.Children.Add(searchStack);
        PageHost.Children.Add(fltRow);

        var rows = new ObservableCollection<SelectableDiskLogRow>();
        var infoLbl = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        void UpdateDiskCounter()
        {
            var sel = rows.Where(r => r.IsSelected).ToList();
            infoLbl.Text = $"Selected: {sel.Count:N0} / {rows.Count:N0} shown ({sel.Sum(x => x.SizeMb):N1} MB)";
        }

        void PopulateDiskRows()
        {
            rows.Clear();
            var q = searchBox.Text.Trim();
            _deepLogsSearch = q;
            var filtered = sourceList.Where(f =>
            {
                if (_deepLogsFilter == "Safe" && !f.IsSafeToClean) return false;
                if (_deepLogsFilter == "Protected" && f.IsSafeToClean) return false;
                if (_deepLogsAppFilter != "All Apps" && !f.SourceApp.Equals(_deepLogsAppFilter, StringComparison.OrdinalIgnoreCase)) return false;
                return string.IsNullOrWhiteSpace(q) || f.FileName.Contains(q, StringComparison.OrdinalIgnoreCase) || f.SourceApp.Contains(q, StringComparison.OrdinalIgnoreCase) || f.FullPath.Contains(q, StringComparison.OrdinalIgnoreCase);
            });
            foreach (var f in filtered)
            {
                var r = new SelectableDiskLogRow(f, _selectedDiskLogPaths.Contains(f.FullPath), (path, selected) =>
                {
                    if (selected) _selectedDiskLogPaths.Add(path);
                    else _selectedDiskLogPaths.Remove(path);
                });
                r.PropertyChanged += (_, _) => UpdateDiskCounter();
                rows.Add(r);
            }
            UpdateDiskCounter();
        }
        appCombo.SelectionChanged += (_, _) =>
        {
            _deepLogsAppFilter = appCombo.SelectedItem?.ToString() ?? "All Apps";
            PopulateDiskRows();
        };
        searchBox.TextChanged += (_, _) => PopulateDiskRows();
        PopulateDiskRows();

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(MakeBtn(IsDryRun ? "Preview Clean Selected Logs (Dry-Run)" : "Clean Selected Disk Logs (LIVE)", async (_, _) =>
        {
            var selected = sourceList.Where(r => _selectedDiskLogPaths.Contains(r.FullPath) && r.IsSafeToClean).ToList();
            if (selected.Count == 0) { System.Windows.MessageBox.Show("Select at least one safe disk log file first.", "No Files Selected", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Disk Log Cleanup" : "Cleaning Selected Disk Logs", async (ct, prog) =>
            {
                var r = _wsoc.LogsManager.CleanSelectedDiskLogs(selected, IsDryRun);
                _lastLogsBanner = $"{(IsDryRun ? "Dry-Run: Would clean" : "Cleaned")} {r.DeletedCount:N0} disk log file(s) ({r.FreedMb:N2} MB, {r.SkippedCount:N0} locked/recent/skipped)."
                                  + (IsDryRun ? " — Switch to LIVE APPLY to delete files for real." : "");
                _lastLogsBannerWarn = IsDryRun;
                if (!IsDryRun)
                {
                    prog.Report(new TaskProgressReport(20, "Refreshing logs summary..."));
                    _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                    if (usingDeep) _deepScan = await _wsoc.DeepScanner.ScanAllDrivesAsync(null, prog, ct);
                    PruneStaleLogSelections();
                }
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 4 : (usingDeep ? 30 : 10));
        }, "PrimaryButton"));
        bar.Children.Add(MakeBtn("Select All Safe", (_, _) =>
        {
            foreach (var r in rows) r.IsSelected = r.IsSafeToClean;
            UpdateDiskCounter();
        }));
        bar.Children.Add(MakeBtn("Deselect All", (_, _) =>
        {
            _selectedDiskLogPaths.Clear();
            foreach (var r in rows) r.IsSelected = false;
            UpdateDiskCounter();
        }));
        bar.Children.Add(infoLbl);
        PageHost.Children.Add(bar);

        PageHost.Children.Add(MakeSectionHeader(usingDeep
            ? $"ALL Installed App & Windows Logs on Disk ({_deepScan!.AllAppAndOsLogs.Count:N0} files • {_deepScan.TotalLogsMb:N2} MB • Uncapped)"
            : $"Quick Scan: Third-Party & OS Log Files ({_logsSummary.ThirdPartyLogFiles.Count:N0} files • {_logsSummary.TotalDiskLogFilesMb:N2} MB)"));

        var dg = new DataGrid { Height = 460, ItemsSource = rows, IsReadOnly = false };
        dg.Columns.Add(new DataGridCheckBoxColumn { Header = "Sel", Binding = new System.Windows.Data.Binding("IsSelected") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged }, Width = 44 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Installed App / Source", Binding = new System.Windows.Data.Binding("SourceApp"), Width = 175, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "File Name", Binding = new System.Windows.Data.Binding("FileName"), Width = 190, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Size (MB)", Binding = new System.Windows.Data.Binding("SizeMb"), Width = 78, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Modified", Binding = new System.Windows.Data.Binding("LastModified") { StringFormat = "yyyy-MM-dd HH:mm" }, Width = 128, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Safe", Binding = new System.Windows.Data.Binding("IsSafeToClean"), Width = 52, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Full Path", Binding = new System.Windows.Data.Binding("FullPath"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });
        PageHost.Children.Add(dg);
    }

    private void BuildEnterpriseLoggingToggleCard()
    {
        var st = _entLogStatus;
        var isActive = st?.OverallState == "ACTIVE";
        var isPartial = st?.OverallState == "PARTIAL";
        var badgeBg = isActive ? "#082C22" : (isPartial ? "#2D1E08" : "#1E293B");
        var badgeFg = isActive ? "#34D399" : (isPartial ? "#FBBF24" : "#94A3B8");
        var badgeText = st is null ? "CHECKING..." : st.OverallState;

        var card = new StackPanel();
        var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel { Margin = new Thickness(0, 0, 14, 0) };
        var titleRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock
        {
            Text = "Enterprise DFIR / SOC Windows Logging",
            FontSize = 14.2, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0)
        });
        titleRow.Children.Add(MakeBadge(badgeText, badgeBg, badgeFg));
        titleRow.Children.Add(new Border { Width = 6 });
        titleRow.Children.Add(MakeBadge("37 CHANNELS • 27 AUDITPOL • PS • FW • DEFENDER", "#0B2440", "#7DD3FC", "#1E3A5F"));
        left.Children.Add(titleRow);
        left.Children.Add(new TextBlock
        {
            Text = "One-click toggle to turn ON/OFF maximum Windows threat-hunting & ransomware forensics (saves an automatic JSON + auditpol rollback snapshot before changing anything; core OS logs & Defender stay protected on turn-off).",
            FontSize = 11.2, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(left, 0);
        topGrid.Children.Add(left);

        // Single-click Pill Toggle Switch + Status label
        var toggleWrap = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        toggleWrap.Children.Add(new TextBlock
        {
            Text = isActive ? "ON  " : "OFF ",
            FontSize = 11.5, FontWeight = FontWeights.Bold,
            Foreground = BrushHex(isActive ? "#34D399" : "#94A3B8"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
        });
        var entToggle = new System.Windows.Controls.CheckBox
        {
            Style = (Style)FindResource("ToggleSwitchStyle"),
            IsChecked = isActive,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = isActive
                ? "Click to turn OFF / revert Enterprise DFIR Logging from rollback snapshot"
                : "Click to turn ON Enterprise DFIR / SOC Logging (respects DRY-RUN / LIVE mode)"
        };
        entToggle.Click += async (_, _) =>
        {
            var turnOn = entToggle.IsChecked == true;
            var modeTag = IsDryRun ? "DRY-RUN PREVIEW" : "LIVE APPLY";
            if (!IsDryRun)
            {
                var confirmMsg = turnOn
                    ? $"Enable Enterprise DFIR / SOC Windows Logging ({modeTag})?\n\n" +
                      $"• 37 critical DFIR channels ({(_entCompactSizing ? "128/64/32 MB Compact" : "1 GB/512 MB/256 MB Enterprise")})\n" +
                      $"• Auto-enable Operational/Admin channels: {(_entAutoOpAdmin ? "YES" : "NO")}\n" +
                      $"• 27 Advanced Audit Policies + CmdLine + PS Forensics (ACL-locked C:\\PS_Transcripts)\n" +
                      $"• Defender telemetry + 4 ASR rules + Firewall + SMB + RDP + AppIDSvc + Wecsvc\n" +
                      $"• Sysmon64 (Microsoft-signed download): {(_entInstallSysmon ? "YES" : "NO (opt-in)")}\n" +
                      $"• Retention lock (/rt:true): {(_entRetentionMode ? "YES (stops overwriting when full!)" : "NO (safe Circular mode)")}\n\n" +
                      $"A full rollback snapshot is saved first. Proceed?"
                    : $"Turn OFF / Revert Enterprise DFIR Logging ({modeTag})?\n\n" +
                      $"• Restores saved channel sizes/states, auditpol, registry, Firewall, SMB & services\n" +
                      $"• Core logs (Security, System, Application, Setup, Defender, Sysmon) stay PROTECTED ON\n" +
                      $"• Defender Real-Time Monitoring stays ON.\n\nProceed?";
                var ok = System.Windows.MessageBox.Show(confirmMsg,
                    turnOn ? "Enable Enterprise DFIR Logging" : "Disable Enterprise DFIR Logging",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (ok != MessageBoxResult.Yes)
                {
                    entToggle.IsChecked = !turnOn;
                    return;
                }
            }

            _sound.PlayScanStart();
            await RunBusyAsync(
                turnOn
                    ? (IsDryRun ? "Previewing Enterprise DFIR Logging (ON)" : "Enabling Enterprise DFIR / SOC Logging")
                    : (IsDryRun ? "Previewing Enterprise Logging Revert (OFF)" : "Reverting Enterprise DFIR Logging"),
                async (ct, prog) =>
                {
                    var opts = new EnterpriseLoggingOptions(
                        AutoEnableOperationalAdmin: _entAutoOpAdmin,
                        InstallSysmon: _entInstallSysmon,
                        EnableRetentionMode: _entRetentionMode,
                        CompactLogSizing: _entCompactSizing);
                    var res = turnOn
                        ? await _wsoc.EnterpriseLogging.EnableAsync(opts, IsDryRun, prog, ct)
                        : await _wsoc.EnterpriseLogging.DisableAsync(IsDryRun, prog, ct);
                    _lastEntLogResult = res;
                    _entLogStatus = res.StatusAfter;
                    _lastLogsBanner = res.Summary + (IsDryRun ? " — Switch to LIVE APPLY to apply for real." : "");
                    _lastLogsBannerWarn = IsDryRun || res.FailedSteps > 0;
                    if (!IsDryRun && _logsSummary is not null)
                        _logsSummary = await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                    if (res.FailedSteps > 0 && !IsDryRun) _sound.PlayWarning();
                    else _sound.PlaySuccess();
                    RenderCurrentPage();
                }, estimatedSeconds: IsDryRun ? 4 : (turnOn ? (_entInstallSysmon ? 75 : 40) : 25));
        };
        toggleWrap.Children.Add(entToggle);
        Grid.SetColumn(toggleWrap, 1);
        topGrid.Children.Add(toggleWrap);
        card.Children.Add(topGrid);

        // Live Sub-Component Status Pills
        if (st is not null)
        {
            var pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            void AddPill(string label, bool on)
            {
                pills.Children.Add(MakeBadge($"{label}: {(on ? "ON" : "OFF")}", on ? "#082C22" : "#1E293B", on ? "#34D399" : "#94A3B8"));
                pills.Children.Add(new Border { Width = 5 });
            }
            AddPill($"DFIR CH ({st.EnabledSampleChannels}/{st.TotalSampleChannels})", st.EnabledSampleChannels >= 4);
            AddPill("CMDLINE", st.CmdLineLoggingEnabled);
            AddPill("PS SCRIPTBLOCK", st.PowerShellScriptBlockEnabled);
            AddPill("PS MODULE", st.PowerShellModuleEnabled);
            AddPill("PS TRANSCRIPT", st.PowerShellTranscriptionEnabled);
            AddPill("FIREWALL", st.FirewallLoggingEnabled);
            AddPill("RDP", st.RdpLoggingEnabled);
            AddPill("SYSMON", st.SysmonInstalled);
            AddPill("WEF", st.WecsvcRunning);
            AddPill("APPLOCKER SVC", st.AppIdSvcRunning);
            if (st.HasRollbackBackup)
                pills.Children.Add(MakeBadge("ROLLBACK SNAPSHOT READY", "#0B2440", "#7DD3FC"));
            card.Children.Add(pills);
        }

        // Safe Opt-In Options Row
        var optsRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var cAuto = new System.Windows.Controls.CheckBox { Content = "Auto-enable Operational/Admin (skip Debug/Trace)", IsChecked = _entAutoOpAdmin, Margin = new Thickness(0, 0, 14, 3), FontSize = 11.2 };
        cAuto.Checked += (_, _) => _entAutoOpAdmin = true; cAuto.Unchecked += (_, _) => _entAutoOpAdmin = false;
        var cCmp = new System.Windows.Controls.CheckBox { Content = "Compact Sizing (128/64/32 MB, SSD-safe)", IsChecked = _entCompactSizing, Margin = new Thickness(0, 0, 14, 3), FontSize = 11.2, ToolTip = "Recommended when SSD free space is below 15%." };
        cCmp.Checked += (_, _) => _entCompactSizing = true; cCmp.Unchecked += (_, _) => _entCompactSizing = false;
        var cSys = new System.Windows.Controls.CheckBox { Content = "Download & Install Sysmon64 (Microsoft-signed)", IsChecked = _entInstallSysmon, Margin = new Thickness(0, 0, 14, 3), FontSize = 11.2, ToolTip = "Fetches official Sysmon64.exe + olafhartong config, verifies Microsoft Authenticode signature first." };
        cSys.Checked += (_, _) => _entInstallSysmon = true; cSys.Unchecked += (_, _) => _entInstallSysmon = false;
        var cRet = new System.Windows.Controls.CheckBox { Content = "Retention /rt:true (warn: halts logging when full)", IsChecked = _entRetentionMode, Margin = new Thickness(0, 0, 10, 3), FontSize = 11.2 };
        cRet.Checked += (_, _) => _entRetentionMode = true; cRet.Unchecked += (_, _) => _entRetentionMode = false;
        optsRow.Children.Add(cAuto); optsRow.Children.Add(cCmp); optsRow.Children.Add(cSys); optsRow.Children.Add(cRet);
        card.Children.Add(optsRow);

        if (_lastEntLogResult is { Details.Count: > 0 })
        {
            var detBox = new Border
            {
                Background = BrushHex("#061124"), BorderBrush = BrushHex("#1A2E4D"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 8, 0, 0)
            };
            detBox.Child = new TextBlock
            {
                Text = string.Join("\n", _lastEntLogResult.Details),
                FontSize = 10.9, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap,
                FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, monospace")
            };
            card.Children.Add(detBox);
        }

        PageHost.Children.Add(MakeCard(card, hero: true));
    }

    private void PruneStaleLogSelections()
    {
        if (_logsSummary is not null)
        {
            var validEvents = _logsSummary.EventLogs.Select(l => l.LogName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _selectedEventLogNames.RemoveWhere(n => !validEvents.Contains(n));
        }
        var activeFiles = _deepScan is not null
            ? _deepScan.AllAppAndOsLogs
            : (_logsSummary?.ThirdPartyLogFiles ?? []);
        var validFiles = activeFiles.Select(f => f.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _selectedDiskLogPaths.RemoveWhere(p => !validFiles.Contains(p));
    }

    private sealed class SelectableEventLogRow : INotifyPropertyChanged
    {
        private bool _isSelected;
        private bool _isEnabled;
        private long _recordCount;
        private double _sizeMb;
        private readonly Action<string, bool> _onSelectChanged;

        public SelectableEventLogRow(WindowsEventLogInfo item, bool selected, Action<string, bool> onSelectChanged)
        {
            Item = item;
            _isSelected = selected;
            _isEnabled = item.IsEnabled;
            _recordCount = item.RecordCount;
            _sizeMb = item.SizeMb;
            _onSelectChanged = onSelectChanged;
        }

        public WindowsEventLogInfo Item { get; }
        public string LogName => Item.LogName;
        public string CategoryUpper => Item.Category.ToUpperInvariant();
        public bool IsCriticalCore => Item.IsCriticalCore;
        public bool IsClassicLog => Item.IsClassicLog;
        public bool ShowClassicBadge => Item.IsClassicLog && !Item.IsCriticalCore;
        public bool ShowOversizedBadge => _sizeMb >= 10.0;
        public string SizeBadgeText => $"{_sizeMb:N1} MB";
        public string ToggleToolTip => _isEnabled ? $"Disable '{Item.LogName}'" : $"Enable '{Item.LogName}'";
        public string DetailsText => $"Type: {Item.LogType}  •  Records: {_recordCount:N0}  •  Size: {_sizeMb:N2} / {Item.MaxSizeMb:N0} MB  •  Mode: {Item.LogMode}";

        public bool IsEnabled => _isEnabled;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                _onSelectChanged(Item.LogName, _isSelected);
                OnChanged(nameof(IsSelected));
            }
        }

        public void SetSelectedSilent(bool selected)
        {
            if (_isSelected == selected) return;
            _isSelected = selected;
            OnChanged(nameof(IsSelected));
        }

        public void SetEnabled(bool enabled)
        {
            _isEnabled = enabled;
            OnChanged(nameof(IsEnabled));
            OnChanged(nameof(ToggleToolTip));
        }

        public void MarkCleared()
        {
            _recordCount = 0;
            _sizeMb = 0.07;
            OnChanged(nameof(DetailsText));
            OnChanged(nameof(ShowOversizedBadge));
            OnChanged(nameof(SizeBadgeText));
        }

        private void OnChanged(string prop) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private sealed class SelectableDiskLogRow : INotifyPropertyChanged
    {
        private bool _isSelected;
        private readonly Action<string, bool> _onChanged;

        public SelectableDiskLogRow(DiskLogFileInfo item, bool selected, Action<string, bool> onChanged)
        {
            Item = item;
            _isSelected = selected && item.IsSafeToClean;
            _onChanged = onChanged;
        }

        public DiskLogFileInfo Item { get; }
        public string SourceApp => Item.SourceApp;
        public string FileName => Item.FileName;
        public double SizeMb => Item.SizeMb;
        public DateTime LastModified => Item.LastModified;
        public bool IsSafeToClean => Item.IsSafeToClean;
        public string FullPath => Item.FullPath;

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                var next = value && Item.IsSafeToClean;
                if (_isSelected == next) return;
                _isSelected = next;
                _onChanged(Item.FullPath, _isSelected);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
