using System.Windows;
using System.Windows.Controls;
using Wsoc.App.Controls;
using Wsoc.Core.Engines;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.App;

public partial class MainWindow
{
    private bool _gamingIncludeHags = true;
    private bool _gamingIncludeWinVrr = true;
    private bool _gamingIncludePower = true;
    private bool _gamingPruneShaders = true;

    private void BuildGamingView()
    {
        if (_gaming is null)
        {
            var prompt = new StackPanel();
            prompt.Children.Add(MakeSectionHeader("Gaming Ready Command Center", "100% Safe, Microsoft-Supported, Revertible"));
            prompt.Children.Add(new TextBlock
            {
                Text = "Inspect Game Mode, GameDVR capture overhead, HAGS, Windowed Game Optimizations, VRR, actual monitor refresh rate (60Hz vs 144Hz/240Hz), Anti-Cheat preflight (TPM 2.0 / Secure Boot / HVCI), Shader Caches, Gaming Runtimes, and Background RAM Hogs.",
                Foreground = BrushHex("#CBD5E1"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12)
            });
            prompt.Children.Add(MakeBtn("Run Gaming Readiness Scan (~10s)", async (_, _) =>
            {
                if (_snapshot is null) return;
                _sound.PlayScanStart();
                await RunBusyAsync("Analyzing Gaming Readiness", async ct => { _gaming = await _wsoc.Gaming.AssessAsync(_snapshot, ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 10);
            }, "PrimaryButton"));
            PageHost.Children.Add(MakeCard(prompt, hero: true));
            return;
        }

        if (!string.IsNullOrWhiteSpace(_lastGamingBanner))
            PageHost.Children.Add(MakeInfoBanner(_lastGamingBanner, "#082C22", "#10B981", "#A7F3D0"));

        // Hero Readiness Card
        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var gauge = new RadialGauge { Value = _gaming.ReadinessScore, Label = "GAMING READY", AccentColor = "#34D399" };
        Grid.SetColumn(gauge, 0);
        hero.Children.Add(gauge);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        right.Children.Add(new TextBlock { Text = "Safe Gaming Optimization Profile", FontSize = 19, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC") });
        right.Children.Add(new TextBlock
        {
            Text = "No snake-oil registry myths. No Defender/Firewall disabling. Every modification is snapshotted in WSOC Backup Vault for 1-click rollback.",
            FontSize = 12.2, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10)
        });

        int EstimateGamingSeconds() =>
            2 + (_gamingIncludeHags ? 1 : 0) + (_gamingIncludeWinVrr ? 1 : 0) + (_gamingIncludePower ? 1 : 0) + (_gamingPruneShaders ? 3 : 0);

        var gamingSelText = new TextBlock { FontSize = 11.4, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 4) };
        void UpdateGamingSel()
        {
            var cnt = (_gamingIncludeHags ? 1 : 0) + (_gamingIncludeWinVrr ? 1 : 0) + (_gamingIncludePower ? 1 : 0) + (_gamingPruneShaders ? 1 : 0);
            gamingSelText.Text = $"Optional tweaks selected: {cnt}/4 • Est. {TimeEstimateHelper.FormatCompactEstimate(EstimateGamingSeconds())}";
        }
        UpdateGamingSel();

        var selBtnsRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8), VerticalAlignment = VerticalAlignment.Center };
        var chkRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        var cHags = new System.Windows.Controls.CheckBox { Content = "Enable HAGS (Reboot req.)", IsChecked = _gamingIncludeHags, Margin = new Thickness(0, 0, 16, 4) };
        cHags.Checked += (_, _) => { _gamingIncludeHags = true; UpdateGamingSel(); }; cHags.Unchecked += (_, _) => { _gamingIncludeHags = false; UpdateGamingSel(); };
        var cWin = new System.Windows.Controls.CheckBox { Content = "Windowed Opt + VRR", IsChecked = _gamingIncludeWinVrr, Margin = new Thickness(0, 0, 16, 4) };
        cWin.Checked += (_, _) => { _gamingIncludeWinVrr = true; UpdateGamingSel(); }; cWin.Unchecked += (_, _) => { _gamingIncludeWinVrr = false; UpdateGamingSel(); };
        var cPow = new System.Windows.Controls.CheckBox { Content = "Desktop Power Plan", IsChecked = _gamingIncludePower, Margin = new Thickness(0, 0, 16, 4) };
        cPow.Checked += (_, _) => { _gamingIncludePower = true; UpdateGamingSel(); }; cPow.Unchecked += (_, _) => { _gamingIncludePower = false; UpdateGamingSel(); };
        var cShd = new System.Windows.Controls.CheckBox { Content = "Prune >30d Stale Shaders", IsChecked = _gamingPruneShaders, Margin = new Thickness(0, 0, 0, 4) };
        cShd.Checked += (_, _) => { _gamingPruneShaders = true; UpdateGamingSel(); }; cShd.Unchecked += (_, _) => { _gamingPruneShaders = false; UpdateGamingSel(); };

        var gSelAll = MakeBtn("Select All", (_, _) => { cHags.IsChecked = cWin.IsChecked = cPow.IsChecked = cShd.IsChecked = true; }, "SecondaryButton", new Thickness(0, 0, 6, 4));
        gSelAll.Padding = new Thickness(10, 4, 10, 4); gSelAll.FontSize = 11.2;
        var gDeselAll = MakeBtn("Deselect All", (_, _) => { cHags.IsChecked = cWin.IsChecked = cPow.IsChecked = cShd.IsChecked = false; }, "SecondaryButton", new Thickness(0, 0, 4, 4));
        gDeselAll.Padding = new Thickness(10, 4, 10, 4); gDeselAll.FontSize = 11.2;
        selBtnsRow.Children.Add(gSelAll); selBtnsRow.Children.Add(gDeselAll); selBtnsRow.Children.Add(gamingSelText);
        right.Children.Add(selBtnsRow);

        chkRow.Children.Add(cHags); chkRow.Children.Add(cWin); chkRow.Children.Add(cPow); chkRow.Children.Add(cShd);
        right.Children.Add(chkRow);

        var btns = new WrapPanel();
        var gEst = EstimateGamingSeconds();
        btns.Children.Add(MakeBtn(IsDryRun ? $"Preview Gaming Profile ({TimeEstimateHelper.FormatCompactEstimate(gEst)})" : $"Apply Gaming Ready Profile ({TimeEstimateHelper.FormatCompactEstimate(gEst)})", async (_, _) =>
        {
            if (_snapshot is null) return;
            var runEst = EstimateGamingSeconds();
            _sound.PlayScanStart();
            await RunBusyAsync(IsDryRun ? "Previewing Gaming Ready Profile" : "Applying Safe Gaming Ready Profile", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(25, "Applying Game Mode, GameDVR & selected gaming optimizations..."));
                var msgs = await _wsoc.Gaming.ApplySafeGamingProfileAsync(
                    _snapshot, _gamingIncludeHags, _gamingIncludeWinVrr, _gamingIncludePower, _gamingPruneShaders, IsDryRun, ct);
                prog.Report(new TaskProgressReport(75, "Re-evaluating Gaming Readiness telemetry..."));
                _snapshot = await _wsoc.Detector.CaptureSnapshotAsync(_wsoc.Logger.WorkspaceDir, ct);
                _gaming = await _wsoc.Gaming.AssessAsync(_snapshot, ct);
                _lastGamingBanner = string.Join("  •  ", msgs);
                if (msgs.Any(m => m.StartsWith("[WARN]", StringComparison.OrdinalIgnoreCase))) _sound.PlayWarning();
                else _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: runEst);
        }, "PrimaryButton"));
        btns.Children.Add(MakeBtn("Open Display Settings", (_, _) => ProcessRunner.TryLaunchUri("ms-settings:display-advancedgraphics")));
        btns.Children.Add(MakeBtn("Open Core Isolation (VBS)", (_, _) => ProcessRunner.TryLaunchUri("windowsdefender://coreisolation")));
        btns.Children.Add(MakeBtn("Go to Driver Center", (_, _) => NavigateToPage("Drivers")));
        right.Children.Add(btns);
        Grid.SetColumn(right, 1);
        hero.Children.Add(right);
        PageHost.Children.Add(MakeCard(hero, hero: true));

        // Display Refresh Rate & Anti-Cheat Preflight Row
        var midGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var dispStack = new StackPanel();
        dispStack.Children.Add(MakeSectionHeader("Monitor Refresh Rate Check"));
        if (_gaming.Displays.Count == 0)
            dispStack.Children.Add(new TextBlock { Text = "No active display adapters enumerated.", Foreground = BrushHex("#94A3B8") });
        foreach (var d in _gaming.Displays)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            row.Children.Add(new TextBlock { Text = $"{d.MonitorName} ({d.Width}x{d.Height})", FontSize = 12.2, Foreground = BrushHex("#E2E8F0"), FontWeight = FontWeights.SemiBold });
            var rightStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
            rightStack.Children.Add(new TextBlock { Text = $"{d.CurrentRefreshHz} Hz / Max {d.MaxSupportedRefreshHz} Hz  ", FontSize = 12, Foreground = BrushHex(d.IsOptimal ? "#34D399" : "#FBBF24") });
            rightStack.Children.Add(MakeStatusBadge(d.IsOptimal ? CheckStatus.Pass : CheckStatus.Warn));
            row.Children.Add(rightStack);
            dispStack.Children.Add(row);
        }
        dispStack.Children.Add(MakeBtn("Adjust Monitor Hz", (_, _) => ProcessRunner.TryLaunchUri("ms-settings:display-advanced"), "SecondaryButton", new Thickness(0, 10, 0, 0)));
        var dispCard = MakeCard(dispStack, margin: new Thickness(0));
        Grid.SetColumn(dispCard, 0);
        midGrid.Children.Add(dispCard);

        var acStack = new StackPanel();
        acStack.Children.Add(MakeSectionHeader("Anti-Cheat Preflight (Vanguard / EAC / FACEIT)"));
        AddPreflightRow(acStack, "TPM 2.0 Security Processor", _gaming.Tpm2Ready);
        AddPreflightRow(acStack, "UEFI Secure Boot", _gaming.SecureBootEnabled);
        AddPreflightRow(acStack, "UEFI Boot Mode (vs Legacy BIOS)", _gaming.UefiMode);
        AddPreflightRow(acStack, "Memory Integrity (HVCI / VBS)", _gaming.VbsHvciEnabled, advisory: true);
        var acCard = MakeCard(acStack, margin: new Thickness(0));
        Grid.SetColumn(acCard, 2);
        midGrid.Children.Add(acCard);
        PageHost.Children.Add(midGrid);

        // Gaming Pipeline Settings Cards
        PageHost.Children.Add(MakeSectionHeader("Gaming System Settings & Security-vs-FPS Matrix"));
        foreach (var s in _gaming.Settings)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var sp = new StackPanel();
            var tr = new WrapPanel();
            tr.Children.Add(new TextBlock { Text = s.Title, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            tr.Children.Add(MakeStatusBadge(s.Status));
            var rBadge = MakeRiskBadge(s.Risk); rBadge.Margin = new Thickness(6, 0, 0, 0);
            tr.Children.Add(rBadge);
            sp.Children.Add(tr);
            sp.Children.Add(new TextBlock { Text = s.Description, FontSize = 11.8, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) });
            sp.Children.Add(new TextBlock { Text = $"Current: {s.CurrentState}  •  Recommended: {s.RecommendedState}  •  {s.SafetyNote}", FontSize = 11, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(sp, 0);
            g.Children.Add(sp);
            PageHost.Children.Add(MakeCard(g, margin: new Thickness(0, 0, 0, 8)));
        }

        // Gaming Runtimes & Launchers
        PageHost.Children.Add(MakeSectionHeader("Gaming Runtimes & Launchers Verification"));
        var rtStack = new StackPanel();
        foreach (var rt in _gaming.Runtimes)
        {
            var g = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            var r1 = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            r1.Children.Add(new TextBlock { Text = rt.Name, FontWeight = FontWeights.SemiBold, FontSize = 12.5, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            r1.Children.Add(MakeStatusBadge(rt.IsInstalled ? CheckStatus.Pass : CheckStatus.Info));
            left.Children.Add(r1);
            left.Children.Add(new TextBlock { Text = $"{rt.Category} • {rt.InstalledVersion} • WinGet: {rt.WingetId}", FontSize = 11, Foreground = BrushHex("#64748B") });
            Grid.SetColumn(left, 0); g.Children.Add(left);

            var rBtns = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!rt.IsInstalled && !string.IsNullOrEmpty(rt.WingetId))
            {
                rBtns.Children.Add(MakeBtn("Install via WinGet", async (_, _) =>
                {
                    _sound.PlayScanStart();
                    await RunBusyAsync($"Installing {rt.Name}", async ct =>
                    {
                        var r = await _wsoc.Drivers.InstallWingetPackageAsync(rt.WingetId, ct);
                        _lastGamingBanner = r.Message;
                        if (r.Succeeded) _sound.PlaySuccess(); else _sound.PlayWarning();
                        if (_snapshot is not null) _gaming = await _wsoc.Gaming.AssessAsync(_snapshot, ct);
                        RenderCurrentPage();
                    }, estimatedSeconds: 45);
                }, "SecondaryButton", new Thickness(0, 0, 6, 0)));
            }
            rBtns.Children.Add(MakeBtn("Official Site", (_, _) => ProcessRunner.TryLaunchUri(rt.OfficialUrl), "SecondaryButton", new Thickness(0)));
            Grid.SetColumn(rBtns, 1); g.Children.Add(rBtns);
            rtStack.Children.Add(g);
        }
        PageHost.Children.Add(MakeCard(rtStack));

        // Shader Cache Sizes & Background Resource Hogs
        var botGrid = new Grid();
        botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        botGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var shdStack = new StackPanel();
        shdStack.Children.Add(MakeSectionHeader("GPU Shader Caches (Stale >30d Protected)"));
        if (_gaming.ShaderCaches.Count == 0)
            shdStack.Children.Add(new TextBlock { Text = "No GPU shader cache folders detected yet.", Foreground = BrushHex("#94A3B8") });
        foreach (var sc in _gaming.ShaderCaches)
            shdStack.Children.Add(new TextBlock { Text = $"• {sc.Vendor}: {sc.TotalMb:N1} MB total ({sc.Stale30DayMb:N1} MB older than 30d)", FontSize = 11.8, Foreground = BrushHex("#CBD5E1"), Margin = new Thickness(0, 2, 0, 2) });
        var shdCard = MakeCard(shdStack, margin: new Thickness(0));
        Grid.SetColumn(shdCard, 0); botGrid.Children.Add(shdCard);

        var hogStack = new StackPanel();
        hogStack.Children.Add(MakeSectionHeader("Top Background RAM Consumers (Read-Only)"));
        foreach (var h in _gaming.BackgroundHogs.Take(7))
            hogStack.Children.Add(new TextBlock
            {
                Text = $"• {h.Name} (PID {h.Pid}): {h.MemoryMb:N0} MB — {(h.IsProtected ? "Protected" : "Closable")}",
                FontSize = 11.5,
                Foreground = BrushHex(h.IsProtected ? "#6EE7B7" : (h.MemoryMb > 800 ? "#FBBF24" : "#CBD5E1")),
                Margin = new Thickness(0, 2, 0, 2)
            });
        var hogCard = MakeCard(hogStack, margin: new Thickness(0));
        Grid.SetColumn(hogCard, 2); botGrid.Children.Add(hogCard);
        PageHost.Children.Add(botGrid);
    }

    private static void AddPreflightRow(System.Windows.Controls.Panel panel, string label, bool ok, bool advisory = false)
    {
        var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
        g.Children.Add(new TextBlock { Text = label, FontSize = 12.2, Foreground = BrushHex("#E2E8F0"), VerticalAlignment = VerticalAlignment.Center });
        var badge = ok ? MakeStatusBadge(CheckStatus.Pass) : MakeStatusBadge(advisory ? CheckStatus.Info : CheckStatus.Warn);
        badge.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        g.Children.Add(badge);
        panel.Children.Add(g);
    }
}
