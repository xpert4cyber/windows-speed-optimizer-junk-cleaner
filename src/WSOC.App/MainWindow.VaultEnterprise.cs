using System.Windows;
using System.Windows.Controls;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.App;

public partial class MainWindow
{
    private readonly HashSet<string> _selectedStartupIds = new(StringComparer.OrdinalIgnoreCase);

    private void BuildRepairView()
    {
        // Deep Repair Runner
        var repStack = new StackPanel();
        repStack.Children.Add(MakeSectionHeader("Deep Windows OS Integrity & Repair", "Live Parsed % Progress, ETA & Cancel Support"));
        repStack.Children.Add(new TextBlock
        {
            Text = "Estimated times vary by SSD/NVMe speed and Windows Update connection. Progress percentages from DISM & SFC stream live into the bottom-right task bar.",
            FontSize = 11.4, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10)
        });
        var repBtns = new WrapPanel();
        repBtns.Children.Add(MakeBtn("DISM /CheckHealth (~10s)", async (_, _) => await RunRepairActionAsync("DISM /CheckHealth", 10, (onLine, ct) => _wsoc.Repair.RunDismCheckHealthAsync(onLine, ct)), "PrimaryButton"));
        repBtns.Children.Add(MakeBtn("DISM /ScanHealth (~2m)", async (_, _) => await RunRepairActionAsync("DISM /ScanHealth", 120, (onLine, ct) => _wsoc.Repair.RunDismScanHealthAsync(onLine, ct))));
        repBtns.Children.Add(MakeBtn("DISM /RestoreHealth (~5m)", async (_, _) => await RunRepairActionAsync("DISM /RestoreHealth", 300, (onLine, ct) => _wsoc.Repair.RunDismRestoreHealthAsync(onLine, ct))));
        repBtns.Children.Add(MakeBtn("SFC /scannow (~3m)", async (_, _) => await RunRepairActionAsync("SFC /scannow", 180, (onLine, ct) => _wsoc.Repair.RunSfcScanNowAsync(onLine, ct))));
        repBtns.Children.Add(MakeBtn("CHKDSK /scan (~2m)", async (_, _) => await RunRepairActionAsync("CHKDSK /scan", 120, (onLine, ct) => _wsoc.Repair.RunChkdskScanAsync(onLine, ct))));
        repBtns.Children.Add(MakeBtn("Create Restore Point (~20s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Creating System Restore Point", async ct =>
            {
                var r = await _wsoc.RestorePoints.CreateAsync("WSOC Manual Restore Point", ct);
                _lastRepairBanner = r.Message;
                if (r.Succeeded) _sound.PlaySuccess(); else _sound.PlayWarning();
                RenderCurrentPage();
            }, estimatedSeconds: 20);
        }));
        repBtns.Children.Add(MakeBtn("Open rstrui.exe", (_, _) => _wsoc.RestorePoints.OpenWindowsSystemRestoreUi()));
        repStack.Children.Add(repBtns);
        PageHost.Children.Add(MakeCard(repStack, hero: true));

        if (!string.IsNullOrWhiteSpace(_lastRepairBanner))
            PageHost.Children.Add(MakeInfoBanner(_lastRepairBanner, "#082C22", "#10B981", "#A7F3D0"));

        // WSOC Backup Vault (compatible with WSOC v2.0 .bat backups!)
        var backups = _wsoc.Vault.ListBackups();
        PageHost.Children.Add(MakeSectionHeader($"WSOC Backup & Rollback Vault ({backups.Count} Snapshot(s))", $"Location: {_wsoc.Logger.BackupsDir}"));
        if (backups.Count == 0)
        {
            PageHost.Children.Add(MakeInfoBanner("No backup snapshots created yet. Every time WSOC applies live registry, power plan, Gaming Ready, or NTFS fsutil changes, a full timestamped snapshot is automatically saved here for 1-click rollback."));
        }
        else
        {
            foreach (var b in backups)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var sp = new StackPanel();
                var hdr = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                hdr.Children.Add(new TextBlock { Text = b.Name, FontWeight = FontWeights.Bold, FontSize = 13.2, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
                hdr.Children.Add(MakeBadge($"{b.RegistryEntryCount} REG KEYS", "#0B2440", "#7DD3FC"));
                sp.Children.Add(hdr);
                sp.Children.Add(new TextBlock
                {
                    Text = $"Created: {b.CreatedAt:yyyy-MM-dd HH:mm:ss}  •  Reason: {b.Reason}  •  Power Plan: {(string.IsNullOrEmpty(b.PowerPlanName) ? "N/A" : b.PowerPlanName)}",
                    FontSize = 11.4, Foreground = BrushHex("#94A3B8"), Margin = new Thickness(0, 3, 0, 2)
                });
                if (b.Metadata is not null)
                    sp.Children.Add(new TextBlock { Text = $"fsutil state: MemoryUsage={b.Metadata.FsutilMemoryUsage} | DisableLastAccess={b.Metadata.FsutilDisableLastAccess} | Disable8dot3={b.Metadata.FsutilDisable8dot3}", FontSize = 11, Foreground = BrushHex("#64748B") });
                Grid.SetColumn(sp, 0); g.Children.Add(sp);

                var btns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                btns.Children.Add(MakeBtn("Preview Restore", async (_, _) =>
                {
                    var msgs = await _wsoc.Vault.RestoreBackupAsync(b.DirectoryPath, dryRun: true);
                    _sound.PlaySuccess();
                    System.Windows.MessageBox.Show(string.Join("\n", msgs.Take(25)), "Restore Dry-Run Preview", MessageBoxButton.OK, MessageBoxImage.Information);
                }));
                btns.Children.Add(MakeBtn("Restore Now", async (_, _) =>
                {
                    var confirm = System.Windows.MessageBox.Show($"Revert registry values, Power Plan GUID, and fsutil state from:\n{b.Name}?", "Confirm Rollback", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (confirm != MessageBoxResult.Yes) return;
                    _sound.PlayScanStart();
                    await RunBusyAsync("Restoring snapshot...", async ct =>
                    {
                        var msgs = await _wsoc.Vault.RestoreBackupAsync(b.DirectoryPath, dryRun: false, ct);
                        if (msgs.Any(m => m.StartsWith("[WARN]", StringComparison.OrdinalIgnoreCase) || m.StartsWith("Failed", StringComparison.OrdinalIgnoreCase)))
                            _sound.PlayWarning();
                        else
                            _sound.PlaySuccess();
                        System.Windows.MessageBox.Show(string.Join("\n", msgs.Take(25)), "Rollback Completed", MessageBoxButton.OK, MessageBoxImage.Information);
                        RenderCurrentPage();
                    });
                }, "WarnButton"));
                btns.Children.Add(MakeBtn("Open Folder", (_, _) => ProcessRunner.TryOpenPath(b.DirectoryPath), "SecondaryButton", new Thickness(0)));
                Grid.SetColumn(btns, 1); g.Children.Add(btns);
                PageHost.Children.Add(MakeCard(g, margin: new Thickness(0, 0, 0, 8)));
            }
        }
    }

    private async Task RunRepairActionAsync(string label, int estimatedSeconds, Func<Action<string>, CancellationToken, Task<(bool Succeeded, string Summary)>> fn)
    {
        ConsoleDrawer.Visibility = Visibility.Visible;
        _sound.PlayScanStart();
        await RunBusyAsync(label, async (ct, prog) =>
        {
            var lastPct = 0;
            void OnLine(string line)
            {
                _wsoc.Logger.Info("REPAIR", line);
                var parsed = ExtractPercentFromToolLine(line);
                if (parsed.HasValue) lastPct = parsed.Value;
                prog.Report(new TaskProgressReport(lastPct, line));
            }
            var r = await fn(OnLine, ct);
            _lastRepairBanner = r.Summary;
            if (r.Succeeded) _sound.PlaySuccess(); else _sound.PlayWarning();
            RenderCurrentPage();
        }, estimatedSeconds: estimatedSeconds);
    }

    private void BuildStartupView()
    {
        var bar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        bar.Children.Add(MakeBtn("Scan Startup & Signatures (~8s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Checking Run Keys & Authenticode Signatures", async ct =>
            {
                _startupEntries = await _wsoc.Startup.ListAllAsync(includeSignatures: true, ct);
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: 8);
        }, "PrimaryButton"));
        PageHost.Children.Add(MakeCard(bar));

        if (!string.IsNullOrWhiteSpace(_lastStartupBanner))
            PageHost.Children.Add(MakeInfoBanner(_lastStartupBanner, "#082C22", "#10B981", "#A7F3D0"));

        if (_startupEntries is null)
        {
            PageHost.Children.Add(MakeInfoBanner("Inspect every HKCU/HKLM Run entry and Startup folder item with Authenticode publisher verification, suspicious Temp/Downloads path detection, Select All Safe (Non-Microsoft), and reversible enable/disable."));
            return;
        }

        var manageable = _startupEntries.Where(x => !x.Location.StartsWith("Startup Folder", StringComparison.OrdinalIgnoreCase)).ToList();
        var sCountText = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 4) };
        void RefreshStartupCounter()
        {
            sCountText.Text = $"Selected: {_selectedStartupIds.Count} / {manageable.Count} registry entries";
        }
        RefreshStartupCounter();

        var selBar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        var bSelSafe = MakeBtn("Select All Safe (Non-Microsoft)", (_, _) =>
        {
            _selectedStartupIds.Clear();
            foreach (var x in manageable.Where(e => e.IsEnabled && !StartupManagerService.IsProtectedStartupEntry(e)))
                _selectedStartupIds.Add(x.Id);
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        bSelSafe.Padding = new Thickness(10, 5, 10, 5); bSelSafe.FontSize = 11.3;
        var bDesel = MakeBtn("Deselect All", (_, _) =>
        {
            _selectedStartupIds.Clear();
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        bDesel.Padding = new Thickness(10, 5, 10, 5); bDesel.FontSize = 11.3;
        var bDisSel = MakeBtn("Disable Selected (Reversible)", async (_, _) =>
        {
            var targets = manageable.Where(x => _selectedStartupIds.Contains(x.Id) && x.IsEnabled).ToList();
            if (targets.Count == 0) { System.Windows.MessageBox.Show("Select one or more enabled Registry startup entries first.", "Startup Manager", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            _sound.PlayScanStart();
            await RunBusyAsync("Disabling Selected Startup Entries", async ct =>
            {
                int ok = 0, fail = 0;
                foreach (var t in targets)
                {
                    var r = _wsoc.Startup.SetRegistryEntryEnabled(t, enable: false);
                    if (r.Succeeded) ok++; else fail++;
                }
                _selectedStartupIds.Clear();
                _lastStartupBanner = $"Disabled {ok} startup entry(s) cleanly (reversible)." + (fail > 0 ? $" {fail} required Administrator." : "");
                if (fail > 0 && ok == 0) _sound.PlayWarning(); else _sound.PlaySuccess();
                _startupEntries = await _wsoc.Startup.ListAllAsync(includeSignatures: true, ct);
                RenderCurrentPage();
            }, estimatedSeconds: 6);
        }, "WarnButton", new Thickness(0, 0, 6, 4));
        bDisSel.Padding = new Thickness(10, 5, 10, 5); bDisSel.FontSize = 11.3;
        var bEnSel = MakeBtn("Re-Enable Selected", async (_, _) =>
        {
            var targets = manageable.Where(x => _selectedStartupIds.Contains(x.Id) && !x.IsEnabled).ToList();
            if (targets.Count == 0) { System.Windows.MessageBox.Show("Select one or more disabled Registry startup entries first.", "Startup Manager", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            _sound.PlayScanStart();
            await RunBusyAsync("Re-Enabling Selected Startup Entries", async ct =>
            {
                int ok = 0, fail = 0;
                foreach (var t in targets)
                {
                    var r = _wsoc.Startup.SetRegistryEntryEnabled(t, enable: true);
                    if (r.Succeeded) ok++; else fail++;
                }
                _selectedStartupIds.Clear();
                _lastStartupBanner = $"Re-enabled {ok} startup entry(s)." + (fail > 0 ? $" {fail} required Administrator." : "");
                if (fail > 0 && ok == 0) _sound.PlayWarning(); else _sound.PlaySuccess();
                _startupEntries = await _wsoc.Startup.ListAllAsync(includeSignatures: true, ct);
                RenderCurrentPage();
            }, estimatedSeconds: 6);
        }, "SecondaryButton", new Thickness(0, 0, 4, 4));
        bEnSel.Padding = new Thickness(10, 5, 10, 5); bEnSel.FontSize = 11.3;

        selBar.Children.Add(bSelSafe); selBar.Children.Add(bDesel); selBar.Children.Add(bDisSel); selBar.Children.Add(bEnSel); selBar.Children.Add(sCountText);
        PageHost.Children.Add(selBar);

        PageHost.Children.Add(MakeSectionHeader($"Startup & Persistence Entries ({_startupEntries.Count} total)"));
        foreach (var e in _startupEntries)
        {
            var isFolder = e.Location.StartsWith("Startup Folder", StringComparison.OrdinalIgnoreCase);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new System.Windows.Controls.CheckBox
            {
                IsChecked = _selectedStartupIds.Contains(e.Id),
                IsEnabled = !isFolder,
                VerticalAlignment = VerticalAlignment.Center
            };
            cb.Checked += (_, _) => { _selectedStartupIds.Add(e.Id); RefreshStartupCounter(); };
            cb.Unchecked += (_, _) => { _selectedStartupIds.Remove(e.Id); RefreshStartupCounter(); };
            Grid.SetColumn(cb, 0); g.Children.Add(cb);

            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var tr = new WrapPanel();
            tr.Children.Add(new TextBlock { Text = e.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            tr.Children.Add(e.IsEnabled ? MakeBadge("ENABLED", "#082C22", "#34D399") : MakeBadge("DISABLED", "#1E293B", "#94A3B8"));
            var sigBadge = e.SignatureStatus.Equals("Valid", StringComparison.OrdinalIgnoreCase)
                ? MakeBadge("SIGNED", "#0B2440", "#7DD3FC")
                : MakeBadge(e.SignatureStatus.ToUpperInvariant(), "#2D1E08", "#FBBF24");
            sigBadge.Margin = new Thickness(6, 0, 0, 0);
            tr.Children.Add(sigBadge);
            if (StartupManagerService.IsProtectedStartupEntry(e))
            {
                var pB = MakeBadge("OS / PROTECTED", "#082C22", "#6EE7B7", "#10B981");
                pB.Margin = new Thickness(6, 0, 0, 0);
                tr.Children.Add(pB);
            }
            if (e.IsSuspiciousPath)
            {
                var susp = MakeBadge("SUSPICIOUS PATH", "#331016", "#F87171");
                susp.Margin = new Thickness(6, 0, 0, 0);
                tr.Children.Add(susp);
            }
            sp.Children.Add(tr);
            sp.Children.Add(new TextBlock { Text = $"{e.Scope} • {e.Location} • Publisher: {(string.IsNullOrEmpty(e.Publisher) ? "Unknown/Unsigned" : e.Publisher)}", FontSize = 11, Foreground = BrushHex("#94A3B8"), Margin = new Thickness(0, 3, 0, 1) });
            sp.Children.Add(new TextBlock { Text = e.Command, FontSize = 10.8, Foreground = BrushHex("#64748B"), FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, monospace"), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(sp, 1); g.Children.Add(sp);

            if (!isFolder)
            {
                var btn = MakeBtn(e.IsEnabled ? "Disable (Safe)" : "Re-Enable", async (_, _) =>
                {
                    _sound.PlayScanStart();
                    await RunBusyAsync(e.IsEnabled ? $"Disabling {e.Name}" : $"Re-Enabling {e.Name}", async ct =>
                    {
                        var res = _wsoc.Startup.SetRegistryEntryEnabled(e, !e.IsEnabled);
                        _lastStartupBanner = res.Message;
                        if (res.Succeeded) _sound.PlaySuccess(); else _sound.PlayWarning();
                        _startupEntries = await _wsoc.Startup.ListAllAsync(includeSignatures: true, ct);
                        RenderCurrentPage();
                    }, estimatedSeconds: 5);
                }, "SecondaryButton", new Thickness(0));
                btn.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(btn, 2); g.Children.Add(btn);
            }
            PageHost.Children.Add(MakeCard(g, margin: new Thickness(0, 0, 0, 7)));
        }
    }

    private void BuildEnterpriseView()
    {
        // Compliance Report Exporter
        var repStack = new StackPanel();
        repStack.Children.Add(MakeSectionHeader("Enterprise Compliance Reports (Tamper-Evident SHA-256)"));
        repStack.Children.Add(new TextBlock
        {
            Text = "Generate audit-ready offline reports combining hardware telemetry, 4-pillar scorecards, Junk Cleaner & Performance Engine results, Gaming Readiness, Driver inventory, Lynis-style Security findings, and network benchmarks.",
            FontSize = 12, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
        });
        var repBtns = new WrapPanel();
        repBtns.Children.Add(MakeBtn("Export HTML Report", async (_, _) => await ExportReportInteractiveAsync("html"), "PrimaryButton"));
        repBtns.Children.Add(MakeBtn("Export JSON Report", async (_, _) => await ExportReportInteractiveAsync("json")));
        repBtns.Children.Add(MakeBtn("Export CSV Summary", async (_, _) => await ExportReportInteractiveAsync("csv")));
        repBtns.Children.Add(MakeBtn("Open Workspace Logs & Backups", (_, _) => ProcessRunner.TryOpenPath(_wsoc.Logger.WorkspaceDir)));
        repStack.Children.Add(repBtns);
        PageHost.Children.Add(MakeCard(repStack, hero: true));

        // Interactive CLI Builder
        var cliStack = new StackPanel();
        cliStack.Children.Add(MakeSectionHeader("Headless CLI & Task Scheduler Automation Builder"));
        var cmdBox = new System.Windows.Controls.TextBox
        {
            Style = (Style)FindResource("DarkTextBox"),
            FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas, monospace"),
            IsReadOnly = true,
            Margin = new Thickness(0, 8, 0, 8)
        };
        var modeCombo = new System.Windows.Controls.ComboBox { Width = 220, Margin = new Thickness(0, 0, 10, 0) };
        modeCombo.Items.Add("--scan");
        modeCombo.Items.Add("--all");
        modeCombo.Items.Add("--ram");
        modeCombo.Items.Add("--clean");
        modeCombo.Items.Add("--optimize");
        modeCombo.Items.Add("--logs");
        modeCombo.Items.Add("--enterprise-logs-on");
        modeCombo.Items.Add("--enterprise-logs-off");
        modeCombo.Items.Add("--deepscan");
        modeCombo.Items.Add("--gaming");
        modeCombo.Items.Add("--audit");
        modeCombo.Items.Add("--drivers");
        modeCombo.Items.Add("--net");
        modeCombo.Items.Add("--restore");
        modeCombo.SelectedIndex = 0;

        var cDry = new System.Windows.Controls.CheckBox { Content = "--dryrun", IsChecked = true, Margin = new Thickness(0, 0, 12, 0) };
        var cSil = new System.Windows.Controls.CheckBox { Content = "--silent", IsChecked = true, Margin = new Thickness(0, 0, 12, 0) };
        var cDev = new System.Windows.Controls.CheckBox { Content = "--devcache", Margin = new Thickness(0, 0, 12, 0) };
        var cRep = new System.Windows.Controls.CheckBox { Content = "--report html", IsChecked = true };

        void RebuildCmd()
        {
            var parts = new List<string> { "WSOC.exe", modeCombo.SelectedItem?.ToString() ?? "--all" };
            if (cDry.IsChecked == true) parts.Add("--dryrun");
            if (cSil.IsChecked == true) parts.Add("--silent");
            if (cDev.IsChecked == true) parts.Add("--devcache");
            if (cRep.IsChecked == true) parts.Add("--report html --output C:\\Reports\\wsoc-audit.html");
            cmdBox.Text = string.Join(" ", parts);
        }
        modeCombo.SelectionChanged += (_, _) => RebuildCmd();
        cDry.Checked += (_, _) => RebuildCmd(); cDry.Unchecked += (_, _) => RebuildCmd();
        cSil.Checked += (_, _) => RebuildCmd(); cSil.Unchecked += (_, _) => RebuildCmd();
        cDev.Checked += (_, _) => RebuildCmd(); cDev.Unchecked += (_, _) => RebuildCmd();
        cRep.Checked += (_, _) => RebuildCmd(); cRep.Unchecked += (_, _) => RebuildCmd();
        RebuildCmd();

        var optRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        optRow.Children.Add(modeCombo); optRow.Children.Add(cDry); optRow.Children.Add(cSil); optRow.Children.Add(cDev); optRow.Children.Add(cRep);
        cliStack.Children.Add(optRow);
        cliStack.Children.Add(cmdBox);
        cliStack.Children.Add(MakeBtn("Copy Command to Clipboard", (_, _) =>
        {
            System.Windows.Clipboard.SetText(cmdBox.Text);
            _sound.PlaySuccess();
            _wsoc.Logger.Ok("CLI", "Copied automation command to clipboard.");
        }));
        PageHost.Children.Add(MakeCard(cliStack));

        // About & Supply-Chain Integrity
        var ab = new StackPanel();
        ab.Children.Add(MakeSectionHeader($"About WSOC Enterprise v{WsocOrchestrator.Version}"));
        ab.Children.Add(new TextBlock
        {
            Text = "WSOC (Windows Speed Optimizer & Command Center) is a free, open-source MIT-licensed enterprise utility by Xpert4Cyber.\n\n" +
                   "• 100% Built-In Native Executable (WSOC.exe) — zero external batch scripts, zero installers.\n" +
                   "• Zero Third-Party NuGet Dependencies — pure .NET 10 WPF + Win32/CIM/System32 APIs.\n" +
                   "• Zero Telemetry & Zero Ads — all scans, scores, audio cues, and logs stay strictly local.\n" +
                   "• Zero wmic — 100% compatible with Windows 10 and Windows 11 (24H2 / 26H2+).",
            FontSize = 12, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, LineHeight = 20, Margin = new Thickness(0, 0, 0, 12)
        });
        var links = new WrapPanel();
        links.Children.Add(MakeBtn("Official Website (wsoctool.com)", (_, _) => ProcessRunner.TryLaunchUri("https://www.wsoctool.com/")));
        links.Children.Add(MakeBtn("GitHub Repository", (_, _) => ProcessRunner.TryLaunchUri("https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner")));
        links.Children.Add(MakeBtn("Support / Donate", (_, _) => ProcessRunner.TryLaunchUri("https://www.paypal.com/ncp/payment/NC6X9GYLLUP7G")));
        ab.Children.Add(links);
        PageHost.Children.Add(MakeCard(ab));
    }
}
