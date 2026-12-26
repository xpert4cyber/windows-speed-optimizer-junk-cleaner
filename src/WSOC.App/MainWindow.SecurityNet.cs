using System.Windows;
using System.Windows.Controls;
using Wsoc.App.Controls;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.App;

public partial class MainWindow
{
    private string _portTestHost = "1.1.1.1";
    private string _portTestPort = "443";
    private string _portTestOutput = "";
    private string _secCategoryFilter = "ALL";

    private void BuildSecurityView()
    {
        var bar = new WrapPanel();
        bar.Children.Add(MakeBtn("Run Lynis-Style Security Audit (~15s)", async (_, _) =>
        {
            if (_snapshot is null) return;
            _sound.PlayScanStart();
            await RunBusyAsync("Auditing 30+ CIS/NIST/MITRE Controls", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(20, "Checking Windows Event Logs & audit posture..."));
                _logsSummary ??= await _wsoc.LogsManager.ScanAllLogsAsync(ct);
                prog.Report(new TaskProgressReport(55, "Evaluating Defender, LSA, SMB, PowerShell & persistence..."));
                _security = await _wsoc.Security.AuditAsync(_snapshot, _logsSummary, ct);
                _startupEntries = _security.StartupEntries;
                _hardeningSelectionInitialized = false;
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: 15);
        }, "PrimaryButton"));
        bar.Children.Add(MakeBtn("Open Windows Security", (_, _) => ProcessRunner.TryLaunchUri("windowsdefender://home")));
        bar.Children.Add(MakeBtn("Export Audit Report (HTML)", async (_, _) => await ExportReportInteractiveAsync("html")));
        bar.Children.Add(MakeBtn("Backup Vault Rollback", (_, _) => NavigateToPage("Repair")));
        PageHost.Children.Add(MakeCard(bar));

        if (!string.IsNullOrWhiteSpace(_lastSecurityBanner))
            PageHost.Children.Add(MakeInfoBanner(_lastSecurityBanner, "#082C22", "#10B981", "#A7F3D0"));

        if (_security is null)
        {
            PageHost.Children.Add(MakeInfoBanner("Run the Lynis-style Windows Security Auditing & Hardening Engine to evaluate 30+ controls across Boot/Firmware, Endpoint Defense, Kernel & Memory (HVCI/LSA/WDigest), Authentication, Network Hardening (LLMNR/SMB Signing/SMBv1/RDP/Firewall), PowerShell Logging, Audit Logs, Listening Ports & Authenticode Persistence."));
            return;
        }

        // Hero Hardening Index Card (Lynis-style!)
        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var gauge = new RadialGauge { Value = _security.SecurityScore, Label = $"HARDENING {_security.PostureGrade}", AccentColor = _security.SecurityScore >= 80 ? "#10B981" : (_security.SecurityScore >= 60 ? "#F59E0B" : "#EF4444") };
        Grid.SetColumn(gauge, 0); hero.Children.Add(gauge);

        var passCnt = _security.Findings.Count(f => f.Status == CheckStatus.Pass);
        var warnCnt = _security.Findings.Count(f => f.Status == CheckStatus.Warn);
        var failCnt = _security.Findings.Count(f => f.Status == CheckStatus.Fail);
        var infoCnt = _security.Findings.Count(f => f.Status == CheckStatus.Info);

        var sum = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 0, 0) };
        sum.Children.Add(new TextBlock { Text = "Windows Security Auditing & Hardening Index (Lynis-Style)", FontSize = 18.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC") });
        sum.Children.Add(new TextBlock
        {
            Text = $"{_security.Findings.Count} Tests Executed  •  {passCnt} Passed  •  {warnCnt} Warnings  •  {failCnt} Failed  •  {infoCnt} Suggestions",
            FontSize = 12.6, Foreground = BrushHex("#CBD5E1"), Margin = new Thickness(0, 6, 0, 6)
        });
        var pills = new WrapPanel();
        pills.Children.Add(MakeBadge($"{_security.ListeningPorts.Count} LISTENING PORTS", "#0B2440", "#7DD3FC"));
        pills.Children.Add(new Border { Width = 8 });
        pills.Children.Add(MakeBadge($"{_security.CustomHostsEntries.Count} CUSTOM HOSTS", "#0B2440", "#7DD3FC"));
        pills.Children.Add(new Border { Width = 8 });
        pills.Children.Add(MakeBadge("CIS / NIST 800-53 / MITRE ATT&CK", "#082C22", "#34D399"));
        sum.Children.Add(pills);
        Grid.SetColumn(sum, 1); hero.Children.Add(sum);
        PageHost.Children.Add(MakeCard(hero, hero: true));

        // Safe Reversible Hardening Remediation Engine
        var plan = _wsoc.Hardening.BuildSafeHardeningPlan(_security.Findings);
        if (!_hardeningSelectionInitialized)
        {
            _selectedHardeningIds.Clear();
            foreach (var p in plan.Where(x => x.DefaultSelected)) _selectedHardeningIds.Add(p.Id);
            _hardeningSelectionInitialized = true;
        }

        var unhardened = plan.Where(x => !x.IsAlreadyHardened).ToList();
        var hardPanel = new StackPanel();
        var hardHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        hardHdr.Children.Add(MakeSectionHeader("One-Click Safe Hardening Profile (Backup-Snapshotted)"));
        var hSelCount = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 4) };
        void RefreshHardCounter()
        {
            var est = Math.Max(2, _selectedHardeningIds.Count * 1);
            hSelCount.Text = $"Selected: {_selectedHardeningIds.Count} / {unhardened.Count} pending • Est. {TimeEstimateHelper.FormatCompactEstimate(est)}";
        }
        RefreshHardCounter();

        var hToolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        hToolbar.Children.Add(MakeBtn(IsDryRun ? "Preview Hardening (Dry-Run)" : "Apply Selected Hardening", async (_, _) =>
        {
            if (_snapshot is null || _selectedHardeningIds.Count == 0)
            {
                System.Windows.MessageBox.Show("Select at least one pending hardening control below.", "Hardening Profile", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (!IsDryRun)
            {
                var c = System.Windows.MessageBox.Show($"Apply {_selectedHardeningIds.Count} reversible hardening control(s)?\nWSOC automatically saves a backup snapshot first.", "Confirm Windows Hardening", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (c != MessageBoxResult.Yes) return;
            }
            var runEst = Math.Max(3, _selectedHardeningIds.Count + 4);
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Hardening Changes" : "Applying Safe Windows Hardening", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(25, "Snapshotting prior state & applying selected controls..."));
                var msgs = await _wsoc.Hardening.ApplyHardeningActionsAsync(_selectedHardeningIds, _snapshot, IsDryRun, ct);
                prog.Report(new TaskProgressReport(75, "Re-auditing security posture..."));
                _security = await _wsoc.Security.AuditAsync(_snapshot, _logsSummary, ct);
                _hardeningSelectionInitialized = false;
                _lastSecurityBanner = string.Join("  •  ", msgs);
                if (msgs.Any(m => m.StartsWith("[WARN]", StringComparison.OrdinalIgnoreCase))) _sound.PlayWarning();
                else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: runEst);
        }, "PrimaryButton", new Thickness(0, 0, 6, 4)));
        var hbSelRec = MakeBtn("Select Recommended", (_, _) =>
        {
            _selectedHardeningIds.Clear();
            foreach (var p in unhardened.Where(x => x.DefaultSelected)) _selectedHardeningIds.Add(p.Id);
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        hbSelRec.Padding = new Thickness(10, 5, 10, 5); hbSelRec.FontSize = 11.3;
        var hbSelAll = MakeBtn("Select All Pending", (_, _) =>
        {
            _selectedHardeningIds.Clear();
            foreach (var p in unhardened) _selectedHardeningIds.Add(p.Id);
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        hbSelAll.Padding = new Thickness(10, 5, 10, 5); hbSelAll.FontSize = 11.3;
        var hbDesel = MakeBtn("Deselect All", (_, _) =>
        {
            _selectedHardeningIds.Clear();
            RenderCurrentPage();
        }, "SecondaryButton", new Thickness(0, 0, 4, 4));
        hbDesel.Padding = new Thickness(10, 5, 10, 5); hbDesel.FontSize = 11.3;

        hToolbar.Children.Add(hbSelRec);
        hToolbar.Children.Add(hbSelAll);
        hToolbar.Children.Add(hbDesel);
        hToolbar.Children.Add(hSelCount);
        hardPanel.Children.Add(hardHdr);
        hardPanel.Children.Add(hToolbar);

        foreach (var act in plan)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new System.Windows.Controls.CheckBox
            {
                IsChecked = _selectedHardeningIds.Contains(act.Id),
                IsEnabled = !act.IsAlreadyHardened,
                VerticalAlignment = VerticalAlignment.Center
            };
            cb.Checked += (_, _) => { _selectedHardeningIds.Add(act.Id); RefreshHardCounter(); };
            cb.Unchecked += (_, _) => { _selectedHardeningIds.Remove(act.Id); RefreshHardCounter(); };
            Grid.SetColumn(cb, 0); row.Children.Add(cb);

            var txt = new StackPanel();
            var tr = new WrapPanel();
            tr.Children.Add(new TextBlock { Text = act.Title, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex(act.IsAlreadyHardened ? "#6EE7B7" : "#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            tr.Children.Add(act.IsAlreadyHardened ? MakeBadge("HARDENED", "#082C22", "#34D399") : MakeRiskBadge(act.Risk));
            var rB = MakeBadge(act.BenchmarkRef, "#0B2440", "#7DD3FC", "#1E3A5F"); rB.Margin = new Thickness(6, 0, 0, 0); tr.Children.Add(rB);
            txt.Children.Add(tr);
            txt.Children.Add(new TextBlock { Text = $"Current: {act.CurrentState}  →  Target: {act.TargetState}  •  {act.Impact}", FontSize = 11, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(txt, 1); row.Children.Add(txt);
            hardPanel.Children.Add(row);
        }
        PageHost.Children.Add(MakeCard(hardPanel));

        // Category Filter Chips
        var categories = new[] { "ALL", "WARN/FAIL", "Endpoint Defense", "Kernel & Memory", "Network Hardening", "Authentication", "PowerShell & Logging", "Attack Surface", "Firmware Integrity" };
        var chipBar = new WrapPanel { Margin = new Thickness(0, 4, 0, 10) };
        foreach (var cat in categories)
        {
            var cc = cat;
            var btn = MakeBtn(cat, (_, _) => { _secCategoryFilter = cc; RenderCurrentPage(); },
                _secCategoryFilter == cat ? "PrimaryButton" : "SecondaryButton", new Thickness(0, 0, 6, 6));
            btn.Padding = new Thickness(10, 5, 10, 5);
            btn.FontSize = 11.2;
            chipBar.Children.Add(btn);
        }
        PageHost.Children.Add(chipBar);

        var filtered = _security.Findings.Where(f => _secCategoryFilter switch
        {
            "ALL" => true,
            "WARN/FAIL" => f.Status is CheckStatus.Warn or CheckStatus.Fail,
            _ => f.Category.Contains(_secCategoryFilter, StringComparison.OrdinalIgnoreCase)
        }).ToList();

        PageHost.Children.Add(MakeSectionHeader($"Audit Controls ({filtered.Count} shown)"));
        foreach (var f in filtered)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var tr = new WrapPanel();
            var idB = MakeBadge(f.Id, "#0A1B33", "#38BDF8", "#1E3A5F"); idB.Margin = new Thickness(0, 0, 8, 0); tr.Children.Add(idB);
            tr.Children.Add(new TextBlock { Text = f.Control, FontSize = 12.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            tr.Children.Add(MakeStatusBadge(f.Status));
            var refBadge = MakeBadge(f.BenchmarkRef, "#0B2440", "#7DD3FC", "#1E3A5F"); refBadge.Margin = new Thickness(6, 0, 0, 0); tr.Children.Add(refBadge);
            sp.Children.Add(tr);
            sp.Children.Add(new TextBlock { Text = $"Current: {f.CurrentValue}   |   Target: {f.RecommendedValue}", FontSize = 11.5, Foreground = BrushHex("#E2E8F0"), Margin = new Thickness(0, 3, 0, 2) });
            sp.Children.Add(new TextBlock { Text = $"{f.Impact}  Remediation: {f.Remediation}", FontSize = 11, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(sp, 0); g.Children.Add(sp);

            if (!string.IsNullOrEmpty(f.SettingsUri))
            {
                var openBtn = MakeBtn("Open Setting", (_, _) => ProcessRunner.TryLaunchUri(f.SettingsUri), "SecondaryButton", new Thickness(0));
                openBtn.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(openBtn, 1); g.Children.Add(openBtn);
            }
            PageHost.Children.Add(MakeCard(g, margin: new Thickness(0, 0, 0, 7)));
        }

        // Listening TCP Ports & Signatures
        PageHost.Children.Add(MakeSectionHeader("Active Listening TCP Ports & Binary Signatures"));
        var pDg = new DataGrid { Height = 260, ItemsSource = _security.ListeningPorts };
        pDg.Columns.Add(new DataGridTextColumn { Header = "Port", Binding = new System.Windows.Data.Binding("Port"), Width = 70 });
        pDg.Columns.Add(new DataGridTextColumn { Header = "Bind Addr", Binding = new System.Windows.Data.Binding("LocalAddress"), Width = 115 });
        pDg.Columns.Add(new DataGridTextColumn { Header = "Process", Binding = new System.Windows.Data.Binding("ProcessName"), Width = 140 });
        pDg.Columns.Add(new DataGridTextColumn { Header = "PID", Binding = new System.Windows.Data.Binding("Pid"), Width = 65 });
        pDg.Columns.Add(new DataGridTextColumn { Header = "Signature", Binding = new System.Windows.Data.Binding("SignatureStatus"), Width = 100 });
        pDg.Columns.Add(new DataGridTextColumn { Header = "Publisher / Binary", Binding = new System.Windows.Data.Binding("Publisher"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        PageHost.Children.Add(pDg);
    }

    private void BuildNetworkView()
    {
        var bar = new WrapPanel();
        bar.Children.Add(MakeBtn("Run Latency & DNS Benchmark (~12s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Running Network Latency & DNS Benchmarks", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(20, "Reading physical network adapters & TCP state..."));
                _network = await _wsoc.Network.GetOverviewAsync(ct);
                prog.Report(new TaskProgressReport(50, "Sending ICMP ping/jitter probes (Gateway, 1.1.1.1, 8.8.8.8, 9.9.9.9)..."));
                _latencyBench = await _wsoc.Network.RunLatencyBenchmarkAsync(ct);
                prog.Report(new TaskProgressReport(80, "Measuring uncached UDP DNS resolver speed..."));
                _dnsBench = await _wsoc.Network.RunDnsBenchmarkAsync(ct: ct);
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: 12);
        }, "PrimaryButton"));
        bar.Children.Add(MakeBtn("Flush DNS & Verify TCP (~5s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Flushing DNS/ARP & Verifying TCP Stack", async ct =>
            {
                var log = await _wsoc.Network.FlushAndTuneStackAsync(includeWinsockReset: false, ct);
                _network = await _wsoc.Network.GetOverviewAsync(ct);
                if (log.Any(m => m.StartsWith("[WARN]", StringComparison.OrdinalIgnoreCase))) _sound.PlayWarning();
                else _sound.PlaySuccess();
                RenderCurrentPage();
                System.Windows.MessageBox.Show(string.Join("\n", log), "Network Stack Check", MessageBoxButton.OK, MessageBoxImage.Information);
            }, estimatedSeconds: 5);
        }));
        bar.Children.Add(MakeBtn("Refresh Adapters (~4s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Refreshing Network Adapters", async ct => { _network = await _wsoc.Network.GetOverviewAsync(ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 4);
        }));
        PageHost.Children.Add(MakeCard(bar));

        if (_network is not null)
        {
            var statusRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            statusRow.Children.Add(MakeBadge($"PRIMARY: {_network.PrimaryAdapterType}", "#0B2440", "#7DD3FC", "#38BDF8"));
            statusRow.Children.Add(new Border { Width = 10 });
            statusRow.Children.Add(MakeBadge($"TCP AUTO-TUNING: {_network.TcpAutoTuning}", _network.TcpAutoTuning.Contains("normal", StringComparison.OrdinalIgnoreCase) ? "#082C22" : "#2D1E08", _network.TcpAutoTuning.Contains("normal", StringComparison.OrdinalIgnoreCase) ? "#34D399" : "#FBBF24"));
            statusRow.Children.Add(new Border { Width = 10 });
            statusRow.Children.Add(MakeBadge($"RSS: {_network.TcpRss}", _network.TcpRss.Contains("enabled", StringComparison.OrdinalIgnoreCase) ? "#082C22" : "#2D1E08", _network.TcpRss.Contains("enabled", StringComparison.OrdinalIgnoreCase) ? "#34D399" : "#FBBF24"));
            PageHost.Children.Add(statusRow);

            PageHost.Children.Add(MakeSectionHeader("Network Adapters Inventory"));
            var aDg = new DataGrid { Height = 175, Margin = new Thickness(0, 0, 0, 14), ItemsSource = _network.Adapters };
            aDg.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new System.Windows.Data.Binding("Name"), Width = 125 });
            aDg.Columns.Add(new DataGridTextColumn { Header = "Status", Binding = new System.Windows.Data.Binding("Status"), Width = 75 });
            aDg.Columns.Add(new DataGridTextColumn { Header = "Type", Binding = new System.Windows.Data.Binding("InterfaceType"), Width = 110 });
            aDg.Columns.Add(new DataGridTextColumn { Header = "Mbps", Binding = new System.Windows.Data.Binding("LinkSpeedMbps"), Width = 70 });
            aDg.Columns.Add(new DataGridTextColumn { Header = "IPv4", Binding = new System.Windows.Data.Binding("Ipv4Address"), Width = 120 });
            aDg.Columns.Add(new DataGridTextColumn { Header = "Gateway", Binding = new System.Windows.Data.Binding("Gateway"), Width = 115 });
            aDg.Columns.Add(new DataGridTextColumn { Header = "DNS Servers", Binding = new System.Windows.Data.Binding("DnsServers"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            aDg.Columns.Add(new DataGridTextColumn { Header = "MTU", Binding = new System.Windows.Data.Binding("Mtu"), Width = 60 });
            PageHost.Children.Add(aDg);
        }

        var bGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        bGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var latStack = new StackPanel();
        latStack.Children.Add(MakeSectionHeader("ICMP Latency / Jitter / Loss"));
        if (_latencyBench is null)
            latStack.Children.Add(new TextBlock { Text = "Click 'Run Latency & DNS Benchmark' to test Gateway, 1.1.1.1, 8.8.8.8 & 9.9.9.9.", Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap });
        else
        {
            foreach (var l in _latencyBench)
            {
                var r = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                r.Children.Add(new TextBlock { Text = $"{l.Label} ({l.Target}) — Avg {l.AvgMs:N1} ms • Jitter {l.JitterMs:N1} ms • Loss {l.PacketLossPercent:N0}%", FontSize = 11.8, Foreground = BrushHex("#E2E8F0") });
                r.Children.Add(new System.Windows.Controls.ProgressBar { Value = Math.Clamp(l.AvgMs, 0, 150), Maximum = 150, Height = 6, Margin = new Thickness(0, 3, 0, 0), Foreground = BrushHex(l.Status == CheckStatus.Pass ? "#10B981" : (l.Status == CheckStatus.Warn ? "#F59E0B" : "#38BDF8")) });
                latStack.Children.Add(r);
            }
        }
        var latCard = MakeCard(latStack, margin: new Thickness(0)); Grid.SetColumn(latCard, 0); bGrid.Children.Add(latCard);

        var dnsStack = new StackPanel();
        dnsStack.Children.Add(MakeSectionHeader("UDP DNS Resolver Speed (Uncached)"));
        if (_dnsBench is null)
            dnsStack.Children.Add(new TextBlock { Text = "Compares your active DNS server against Cloudflare, Google & Quad9.", Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap });
        else
        {
            foreach (var d in _dnsBench)
            {
                var r = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
                r.Children.Add(new TextBlock { Text = $"{d.Label} ({d.ServerIp}) — {(d.Succeeded ? $"{d.ResolutionMs:N1} ms" : d.SampleResult)}", FontSize = 11.8, Foreground = BrushHex(d.Succeeded ? "#34D399" : "#F87171") });
                r.Children.Add(new System.Windows.Controls.ProgressBar { Value = d.Succeeded ? Math.Clamp(d.ResolutionMs, 0, 150) : 0, Maximum = 150, Height = 6, Margin = new Thickness(0, 3, 0, 0), Foreground = BrushHex("#38BDF8") });
                dnsStack.Children.Add(r);
            }
        }
        var dnsCard = MakeCard(dnsStack, margin: new Thickness(0)); Grid.SetColumn(dnsCard, 2); bGrid.Children.Add(dnsCard);
        PageHost.Children.Add(bGrid);

        var ptStack = new StackPanel();
        ptStack.Children.Add(MakeSectionHeader("TCP Port Reachability Diagnostics"));
        var ptRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        var hostBox = new System.Windows.Controls.TextBox { Style = (Style)FindResource("DarkTextBox"), Width = 200, Text = _portTestHost, Margin = new Thickness(0, 0, 8, 0) };
        var portBox = new System.Windows.Controls.TextBox { Style = (Style)FindResource("DarkTextBox"), Width = 80, Text = _portTestPort, Margin = new Thickness(0, 0, 8, 0) };
        var ptResText = new TextBlock { Text = _portTestOutput, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), FontSize = 12 };
        var testBtn = MakeBtn("Test TCP Port", async (_, _) =>
        {
            _portTestHost = hostBox.Text.Trim();
            _portTestPort = portBox.Text.Trim();
            if (!int.TryParse(_portTestPort, out var portNum) || portNum is < 1 or > 65535) { _sound.PlayWarning(); ptResText.Text = "Invalid port (1-65535)."; return; }
            _sound.PlayScanStart();
            var r = await NetworkService.TestTcpPortAsync(_portTestHost, portNum);
            _portTestOutput = $"{r.Host}:{r.Port} -> {r.StatusMessage} ({r.LatencyMs:N1} ms)";
            ptResText.Text = _portTestOutput;
            if (r.Reachable) _sound.PlaySuccess(); else _sound.PlayWarning();
        });
        ptRow.Children.Add(hostBox); ptRow.Children.Add(portBox); ptRow.Children.Add(testBtn); ptRow.Children.Add(ptResText);
        ptStack.Children.Add(ptRow);
        PageHost.Children.Add(MakeCard(ptStack));
    }
}
