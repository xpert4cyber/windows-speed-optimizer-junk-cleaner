using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;

namespace Wsoc.App;

public partial class MainWindow
{
    private void BuildCleanerView()
    {
        var estSec = ModuleCatalog.EstimateSeconds(_selectedCleanerIds.Concat(["OPT-05", "OPT-13"]), IsDryRun);
        var selCountText = new TextBlock
        {
            FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
        };
        void RefreshCleanerCounter()
        {
            var e = ModuleCatalog.EstimateSeconds(_selectedCleanerIds.Concat(["OPT-05", "OPT-13"]), IsDryRun);
            selCountText.Text = $"Selected: {_selectedCleanerIds.Count} / {ModuleCatalog.CleanerModules.Count} • Est. {TimeEstimateHelper.FormatCompactEstimate(e)}";
        }
        RefreshCleanerCounter();

        var bar = new StackPanel();
        var topRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        topRow.Children.Add(MakeBtn(
            IsDryRun
                ? $"Scan Selected Junk ({TimeEstimateHelper.FormatCompactEstimate(estSec)})"
                : $"Optimize & Clean Junk ({TimeEstimateHelper.FormatCompactEstimate(estSec)})",
            async (_, _) =>
            {
                if (_snapshot is null) return;
                if (_selectedCleanerIds.Count == 0)
                {
                    System.Windows.MessageBox.Show("Select at least one Junk Cleaner module first (or click 'Select All').", "Junk Cleaner", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _sound.PlayScanStart();
                var ids = _selectedCleanerIds.Concat(["OPT-05", "OPT-13"]).Distinct().ToList();
                var runEst = ModuleCatalog.EstimateSeconds(ids, IsDryRun);
                await RunBusyAsync(IsDryRun ? "Scanning Junk Cleaner Targets" : "Cleaning Disposable Junk Safely", async (ct, prog) =>
                {
                    _lastCleanResults = await _wsoc.RunModulesAsync(ids, _snapshot,
                        new RunOptions(IsDryRun, _includeDevCaches, _allowHiberOffDesktop, false, false, ct),
                        (done, total, stage) =>
                        {
                            var pct = total > 0 ? Math.Clamp((int)Math.Round((done / (double)total) * 100), 1, 99) : 100;
                            prog.Report(new TaskProgressReport(pct, stage));
                        });
                    _estimatedReclaimBytes = _lastCleanResults.Sum(r => r.BytesAffected);
                    _sound.PlaySuccess();
                    RenderCurrentPage();
                }, estimatedSeconds: runEst);
            }, "PrimaryButton"));
        topRow.Children.Add(MakeBtn("Select All", (_, _) => { foreach (var m in ModuleCatalog.CleanerModules) _selectedCleanerIds.Add(m.Id); RenderCurrentPage(); }));
        topRow.Children.Add(MakeBtn("Deselect All", (_, _) => { _selectedCleanerIds.Clear(); RenderCurrentPage(); }));
        topRow.Children.Add(selCountText);
        bar.Children.Add(topRow);

        var optRow = new WrapPanel();
        var devChk = new System.Windows.Controls.CheckBox { Content = "Include Dev Caches (pip / npm / NuGet in CLN-12)", IsChecked = _includeDevCaches, Margin = new Thickness(0, 0, 20, 0) };
        devChk.Checked += (_, _) => _includeDevCaches = true;
        devChk.Unchecked += (_, _) => _includeDevCaches = false;
        optRow.Children.Add(devChk);

        var hibChk = new System.Windows.Controls.CheckBox { Content = "Allow Desktop Hibernation Disable (CLN-08, never affects laptops)", IsChecked = _allowHiberOffDesktop };
        hibChk.Checked += (_, _) => _allowHiberOffDesktop = true;
        hibChk.Unchecked += (_, _) => _allowHiberOffDesktop = false;
        optRow.Children.Add(hibChk);
        bar.Children.Add(optRow);
        PageHost.Children.Add(MakeCard(bar));

        if (_lastCleanResults is { Count: > 0 })
        {
            var totMb = _lastCleanResults.Sum(r => r.BytesAffected) / (1024d * 1024d);
            var verb = _lastCleanResults.First().WasDryRun ? "Estimated Reclaimable" : "Total Tracked Cleaned";
            PageHost.Children.Add(MakeInfoBanner($"{verb}: {totMb:N2} MB ({totMb / 1024d:N3} GB) across {_lastCleanResults.Count} modules (Downloads, Cookies, Passwords & Active Shaders protected).", "#082C22", "#10B981", "#A7F3D0"));
        }

        PageHost.Children.Add(MakeSectionHeader("Junk Cleaner Modules", "ACL-Safe • Reparse-Point Protected • Pending-Reboot Guarded"));
        foreach (var mod in ModuleCatalog.CleanerModules)
        {
            var last = _lastCleanResults?.FirstOrDefault(r => r.ModuleId == mod.Id);
            PageHost.Children.Add(BuildModuleCard(mod, _selectedCleanerIds, last, RefreshCleanerCounter));
        }

        // Deep All-Drives Unnecessary Junk Scanner Card
        BuildDeepJunkSection();
    }

    private void BuildDeepJunkSection()
    {
        PageHost.Children.Add(MakeSectionHeader("Deep All-Drives Junk Discovery", "Scans EVERY Fixed Drive & Directory (Safe Auto-Clean vs Advisory Review)"));
        var card = new StackPanel();
        var top = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        top.Children.Add(MakeBtn(_deepScan is not null ? "Re-Run Deep Scan ALL Drives" : "Deep Scan ALL Drives for Junk", async (_, _) =>
        {
            await RunDeepAllDriveScanInteractiveAsync();
        }, "PrimaryButton", new Thickness(0, 0, 8, 4)));
        if (_deepScan is not null)
        {
            top.Children.Add(MakeBtn("Export Deep Scan (CSV)", async (_, _) =>
            {
                var sfd = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Export Deep Scan CSV",
                    FileName = $"WSOC_DeepScan_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.csv",
                    Filter = "CSV (*.csv)|*.csv"
                };
                if (sfd.ShowDialog() != true) return;
                await DeepDriveScannerService.ExportDeepScanCsvAsync(_deepScan, sfd.FileName);
                _sound.PlaySuccess();
                _lastDeepJunkBanner = $"Exported CSV -> {sfd.FileName}";
                RenderCurrentPage();
            }, "SecondaryButton", new Thickness(0, 0, 8, 4)));
        }
        card.Children.Add(top);

        if (!string.IsNullOrWhiteSpace(_lastDeepJunkBanner))
            card.Children.Add(MakeInfoBanner(_lastDeepJunkBanner, "#082C22", "#10B981", "#A7F3D0"));

        if (_deepScan is null)
        {
            card.Children.Add(new TextBlock
            {
                Text = "Walks every directory on every ready fixed drive to find orphaned crash dumps, stale temp/cache leftovers, Windows.old/$WINDOWS.~BT upgrade leftovers, and extracted driver folders — skipping reparse points, cloud placeholders, Defender, and personal folders.",
                FontSize = 11.4, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap
            });
            PageHost.Children.Add(MakeCard(card));
            return;
        }

        var ds = _deepScan;
        var st = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        st.Children.Add(MakeBadge($"DRIVES: {string.Join(", ", ds.DrivesScanned.Select(d => d.TrimEnd('\\')))}", "#0B2440", "#7DD3FC"));
        st.Children.Add(new Border { Width = 6 });
        st.Children.Add(MakeBadge($"DIRS: {ds.DirectoriesScanned:N0}", "#0B2440", "#38BDF8"));
        st.Children.Add(new Border { Width = 6 });
        st.Children.Add(MakeBadge($"FILES: {ds.FilesInspected:N0}", "#0B2440", "#38BDF8"));
        st.Children.Add(new Border { Width = 6 });
        st.Children.Add(MakeBadge($"SAFE JUNK: {ds.TotalSafeJunkMb:N1} MB", "#082C22", "#34D399"));
        st.Children.Add(new Border { Width = 6 });
        st.Children.Add(MakeBadge($"REVIEW ONLY: {ds.TotalReviewJunkMb:N1} MB", "#2D1E08", "#FBBF24"));
        card.Children.Add(st);

        var junkRows = new ObservableCollection<SelectableDeepJunkRow>(
            ds.JunkCandidates
                .Where(j => _deepJunkFilter switch
                {
                    "Safe" => j.IsSafeToClean,
                    "Review" => !j.IsSafeToClean,
                    _ => true
                })
                .Select(j => new SelectableDeepJunkRow(j, _selectedDeepJunkPaths.Contains(j.FullPath), (path, sel) =>
                {
                    if (sel) _selectedDeepJunkPaths.Add(path);
                    else _selectedDeepJunkPaths.Remove(path);
                })));

        var countLbl = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        void RefreshJunkCnt()
        {
            var s = junkRows.Where(r => r.IsSelected).ToList();
            countLbl.Text = $"Selected: {s.Count:N0} / {junkRows.Count:N0} ({s.Sum(x => x.SizeMb):N1} MB)";
        }
        foreach (var r in junkRows) r.PropertyChanged += (_, _) => RefreshJunkCnt();
        RefreshJunkCnt();

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        foreach (var f in new[] { "All", "Safe", "Review" })
        {
            var fc = f;
            var fb = MakeBtn(f == "Review" ? "Review Only" : f, (_, _) => { _deepJunkFilter = fc; RenderCurrentPage(); },
                _deepJunkFilter == f ? "PrimaryButton" : "SecondaryButton", new Thickness(0, 0, 6, 4));
            fb.Padding = new Thickness(10, 4, 10, 4); fb.FontSize = 11.2;
            bar.Children.Add(fb);
        }
        bar.Children.Add(MakeBtn("Select All Safe", (_, _) => { foreach (var r in junkRows) r.IsSelected = r.IsSafeToClean; RefreshJunkCnt(); }, "SecondaryButton", new Thickness(4, 0, 6, 4)));
        bar.Children.Add(MakeBtn("Deselect All", (_, _) => { _selectedDeepJunkPaths.Clear(); foreach (var r in junkRows) r.IsSelected = false; RefreshJunkCnt(); }, "SecondaryButton", new Thickness(0, 0, 6, 4)));
        bar.Children.Add(MakeBtn(IsDryRun ? "Preview Clean Selected Junk" : "Clean Selected Deep Junk (LIVE)", async (_, _) =>
        {
            var targets = ds.JunkCandidates.Where(j => _selectedDeepJunkPaths.Contains(j.FullPath) && j.IsSafeToClean).ToList();
            if (targets.Count == 0) { System.Windows.MessageBox.Show("Select at least one SAFE junk file first (REVIEW items are protected from auto-delete).", "Deep Junk Cleaner", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Deep Junk Cleanup" : "Cleaning Selected Deep Junk", async (ct, prog) =>
            {
                var r = _wsoc.DeepScanner.CleanSelectedJunk(targets, IsDryRun);
                _lastDeepJunkBanner = $"{(IsDryRun ? "Dry-Run: Would clean" : "Cleaned")} {r.DeletedCount:N0} junk file(s) ({r.FreedMb:N2} MB, {r.SkippedCount:N0} skipped).";
                if (!IsDryRun)
                {
                    _deepScan = await _wsoc.DeepScanner.ScanAllDrivesAsync(null, prog, ct);
                    var validPaths = _deepScan.JunkCandidates.Where(j => j.IsSafeToClean).Select(j => j.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    _selectedDeepJunkPaths.RemoveWhere(p => !validPaths.Contains(p));
                }
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: IsDryRun ? 4 : 30);
        }, IsDryRun ? "PrimaryButton" : "WarnButton", new Thickness(0, 0, 4, 4)));
        bar.Children.Add(countLbl);
        card.Children.Add(bar);

        var dg = new DataGrid { Height = 360, ItemsSource = junkRows, IsReadOnly = false };
        dg.Columns.Add(new DataGridCheckBoxColumn { Header = "Sel", Binding = new System.Windows.Data.Binding("IsSelected") { UpdateSourceTrigger = System.Windows.Data.UpdateSourceTrigger.PropertyChanged }, Width = 42 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Tier", Binding = new System.Windows.Data.Binding("SafetyTier"), Width = 68, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Category", Binding = new System.Windows.Data.Binding("Category"), Width = 155, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Size (MB)", Binding = new System.Windows.Data.Binding("SizeMb"), Width = 78, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Drive", Binding = new System.Windows.Data.Binding("DriveRoot"), Width = 54, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "File / Folder", Binding = new System.Windows.Data.Binding("FileName"), Width = 165, IsReadOnly = true });
        dg.Columns.Add(new DataGridTextColumn { Header = "Full Path", Binding = new System.Windows.Data.Binding("FullPath"), Width = new DataGridLength(1, DataGridLengthUnitType.Star), IsReadOnly = true });
        card.Children.Add(dg);
        PageHost.Children.Add(MakeCard(card));
    }

    private sealed class SelectableDeepJunkRow : INotifyPropertyChanged
    {
        private bool _isSelected;
        private readonly Action<string, bool> _onChanged;

        public SelectableDeepJunkRow(DeepJunkItem item, bool selected, Action<string, bool> onChanged)
        {
            Item = item;
            _isSelected = selected && item.IsSafeToClean;
            _onChanged = onChanged;
        }

        public DeepJunkItem Item { get; }
        public string SafetyTier => Item.SafetyTier;
        public string Category => Item.Category;
        public double SizeMb => Item.SizeMb;
        public string DriveRoot => Item.DriveRoot;
        public string FileName => Item.FileName;
        public string FullPath => Item.FullPath;
        public bool IsSafeToClean => Item.IsSafeToClean;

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

    private void BuildOptimizerView()
    {
        var estSec = ModuleCatalog.EstimateSeconds(_selectedOptimizerIds, IsDryRun);
        var fullEstSec = ModuleCatalog.EstimateSeconds(ModuleCatalog.AllModules.Select(m => m.Id), IsDryRun);
        var selCountText = new TextBlock
        {
            FontSize = 11.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
        };
        void RefreshOptCounter()
        {
            var e = ModuleCatalog.EstimateSeconds(_selectedOptimizerIds, IsDryRun);
            selCountText.Text = $"Selected: {_selectedOptimizerIds.Count} / {ModuleCatalog.OptimizerModules.Count} • Est. {TimeEstimateHelper.FormatCompactEstimate(e)}";
        }
        RefreshOptCounter();

        var bar = new StackPanel();
        var topRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        topRow.Children.Add(MakeBtn(
            IsDryRun
                ? $"Preview Performance Engine ({TimeEstimateHelper.FormatCompactEstimate(estSec)})"
                : $"Apply Performance Tuning ({TimeEstimateHelper.FormatCompactEstimate(estSec)})",
            async (_, _) =>
            {
                if (_snapshot is null) return;
                if (_selectedOptimizerIds.Count == 0)
                {
                    System.Windows.MessageBox.Show("Select at least one Performance Engine module first (or click 'Select All').", "Performance Engine", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                _sound.PlayScanStart();
                var ids = _selectedOptimizerIds.ToList();
                var runEst = ModuleCatalog.EstimateSeconds(ids, IsDryRun);
                await RunBusyAsync(IsDryRun ? "Previewing Performance Engine Tweaks" : "Applying Performance Engine (With Backup)", async (ct, prog) =>
                {
                    _lastBoostResults = await _wsoc.RunModulesAsync(ids, _snapshot,
                        new RunOptions(IsDryRun, _includeDevCaches, _allowHiberOffDesktop, _createRestorePoint, false, ct),
                        (done, total, stage) =>
                        {
                            var pct = total > 0 ? Math.Clamp((int)Math.Round((done / (double)total) * 100), 1, 99) : 100;
                            prog.Report(new TaskProgressReport(pct, stage));
                        });
                    _snapshot = await _wsoc.Detector.CaptureSnapshotAsync(_wsoc.Logger.WorkspaceDir, ct);
                    _sound.PlaySuccess();
                    RenderCurrentPage();
                }, estimatedSeconds: runEst);
            }, "PrimaryButton"));
        topRow.Children.Add(MakeBtn($"Run Full Suite ({TimeEstimateHelper.FormatCompactEstimate(fullEstSec)})", async (_, _) =>
        {
            if (_snapshot is null) return;
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Simulating Full Optimization Suite" : "Running Full Junk + Performance Suite", async (ct, prog) =>
            {
                var res = await _wsoc.RunFullOptimizationAsync(_snapshot,
                    new RunOptions(IsDryRun, _includeDevCaches, _allowHiberOffDesktop, _createRestorePoint, false, ct),
                    (done, total, stage) =>
                    {
                        var pct = total > 0 ? Math.Clamp((int)Math.Round((done / (double)total) * 100), 1, 99) : 100;
                        prog.Report(new TaskProgressReport(pct, stage));
                    });
                _lastCleanResults = res.Where(r => r.ModuleId.StartsWith("CLN-", StringComparison.Ordinal)).ToList();
                _lastBoostResults = res.Where(r => r.ModuleId.StartsWith("OPT-", StringComparison.Ordinal)).ToList();
                _estimatedReclaimBytes = _lastCleanResults.Sum(r => r.BytesAffected);
                _snapshot = await _wsoc.Detector.CaptureSnapshotAsync(_wsoc.Logger.WorkspaceDir, ct);
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: fullEstSec);
        }));
        topRow.Children.Add(MakeBtn("Select All", (_, _) => { foreach (var m in ModuleCatalog.OptimizerModules) _selectedOptimizerIds.Add(m.Id); RenderCurrentPage(); }));
        topRow.Children.Add(MakeBtn("Deselect All", (_, _) => { _selectedOptimizerIds.Clear(); RenderCurrentPage(); }));
        topRow.Children.Add(MakeBtn("Rollback Vault", (_, _) => NavigateToPage("Repair")));
        topRow.Children.Add(selCountText);
        bar.Children.Add(topRow);

        var rpChk = new System.Windows.Controls.CheckBox
        {
            Content = "Create Windows System Restore Point before live registry/system edits (recommended)",
            IsChecked = _createRestorePoint
        };
        rpChk.Checked += (_, _) => _createRestorePoint = true;
        rpChk.Unchecked += (_, _) => _createRestorePoint = false;
        bar.Children.Add(rpChk);
        PageHost.Children.Add(MakeCard(bar));

        PageHost.Children.Add(MakeSectionHeader("Performance Engine Modules", "Exact Pre-Edit Backup • Laptop/Desktop Aware • Zero wmic"));
        foreach (var mod in ModuleCatalog.OptimizerModules)
        {
            var last = _lastBoostResults?.FirstOrDefault(r => r.ModuleId == mod.Id);
            PageHost.Children.Add(BuildModuleCard(mod, _selectedOptimizerIds, last, RefreshOptCounter));
        }
    }

    private Border BuildModuleCard(WsocModuleDescriptor mod, HashSet<string> selectedSet, ModuleExecutionResult? lastResult, Action? onSelectionChanged = null)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var chk = new System.Windows.Controls.CheckBox { IsChecked = selectedSet.Contains(mod.Id), VerticalAlignment = VerticalAlignment.Center };
        chk.Checked += (_, _) => { selectedSet.Add(mod.Id); onSelectionChanged?.Invoke(); };
        chk.Unchecked += (_, _) => { selectedSet.Remove(mod.Id); onSelectionChanged?.Invoke(); };
        Grid.SetColumn(chk, 0);
        g.Children.Add(chk);

        var isCleaner = mod.Id.StartsWith("CLN-", StringComparison.Ordinal);
        var idPill = new Border
        {
            Height = 28, Padding = new Thickness(8, 2, 8, 2), CornerRadius = new CornerRadius(7),
            Background = BrushHex(isCleaner ? "#0A2540" : "#0B2E27"),
            BorderBrush = BrushHex(isCleaner ? "#38BDF8" : "#10B981"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Child = new TextBlock { Text = mod.Id, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = BrushHex(isCleaner ? "#7DD3FC" : "#6EE7B7"), FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, monospace"), VerticalAlignment = VerticalAlignment.Center }
        };
        Grid.SetColumn(idPill, 1);
        g.Children.Add(idPill);

        var info = new StackPanel { Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var titleRow = new WrapPanel();
        titleRow.Children.Add(new TextBlock { Text = mod.Name, FontSize = 13.2, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
        titleRow.Children.Add(MakeRiskBadge(mod.Risk));
        var etaB = MakeEtaBadge(IsDryRun ? Math.Max(1, mod.EstimatedSeconds / 2) : mod.EstimatedSeconds);
        etaB.Margin = new Thickness(6, 0, 0, 0);
        titleRow.Children.Add(etaB);
        if (mod.Reversible)
        {
            var rev = MakeBadge("REVERTIBLE", "#0B2440", "#7DD3FC", "#0284C7");
            rev.Margin = new Thickness(6, 0, 0, 0);
            titleRow.Children.Add(rev);
        }
        info.Children.Add(titleRow);
        info.Children.Add(new TextBlock { Text = mod.Summary, FontSize = 11.8, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) });
        info.Children.Add(new TextBlock { Text = $"Safety Guard: {mod.SafetyGuard}", FontSize = 11, Foreground = BrushHex("#6EE7B7"), TextWrapping = TextWrapping.Wrap });
        if (lastResult is not null)
        {
            info.Children.Add(new TextBlock
            {
                Text = $"Last Run ({(lastResult.WasDryRun ? "Dry-Run" : "Live")} • {lastResult.Duration.TotalSeconds:N1}s): {lastResult.Summary}",
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushHex(lastResult.Succeeded ? "#38BDF8" : "#FBBF24"),
                Margin = new Thickness(0, 3, 0, 0)
            });
        }
        Grid.SetColumn(info, 2);
        g.Children.Add(info);

        var runEstOne = IsDryRun ? Math.Max(1, mod.EstimatedSeconds / 2) : mod.EstimatedSeconds;
        var runOne = MakeBtn($"Run (~{runEstOne}s)", async (_, _) =>
        {
            if (_snapshot is null) return;
            _sound.PlayScanStart();
            await RunBusyAsync($"Running {mod.Id}: {mod.Name}", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(20, $"Executing {mod.Id}..."));
                var r = await _wsoc.RunModulesAsync([mod.Id], _snapshot,
                    new RunOptions(IsDryRun, _includeDevCaches, _allowHiberOffDesktop, false, false, ct));
                if (mod.Id.StartsWith("CLN-", StringComparison.Ordinal))
                    _lastCleanResults = (_lastCleanResults ?? []).Where(x => x.ModuleId != mod.Id).Concat(r).ToList();
                else
                    _lastBoostResults = (_lastBoostResults ?? []).Where(x => x.ModuleId != mod.Id).Concat(r).ToList();
                if (r.All(x => x.Succeeded)) _sound.PlaySuccess(); else _sound.PlayWarning();
                RenderCurrentPage();
            }, estimatedSeconds: runEstOne);
        }, "SecondaryButton", new Thickness(0));
        runOne.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(runOne, 3);
        g.Children.Add(runOne);

        return MakeCard(g, margin: new Thickness(0, 0, 0, 8));
    }
}
