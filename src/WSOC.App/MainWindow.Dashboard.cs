using System.Windows;
using System.Windows.Controls;
using Wsoc.App.Controls;
using Wsoc.Core.Models;
using Wsoc.Core.Telemetry;

namespace Wsoc.App;

public partial class MainWindow
{
    private void BuildDashboardView()
    {
        if (_snapshot is null)
        {
            PageHost.Children.Add(MakeInfoBanner("Initializing Windows hardware specifications, storage health, and system telemetry..."));
            return;
        }

        var scores = _fullScan?.Scores ?? ScoringEngine.Compute(_snapshot, _estimatedReclaimBytes, _gaming, _security);

        // 1. HERO FULL SYSTEM SCAN BANNER (Large prominent button!)
        var heroScanGrid = new Grid();
        heroScanGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        heroScanGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var scanInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
        var badgeRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        var heroBadgeText = _fullScan is not null && _deepScan is not null
            ? "FULL + DEEP SCAN COMPLETE"
            : (_fullScan is not null ? "SCAN COMPLETE" : (_deepScan is not null ? "DEEP SCAN COMPLETE" : "READY TO ANALYZE"));
        var heroMetaText = _fullScan is not null && _deepScan is not null
            ? $"   Quick {_fullScan.CompletedAt:HH:mm:ss} ({_fullScan.Bottlenecks.Count} findings) • Deep {_deepScan.ScannedAt:HH:mm:ss} ({_deepScan.AllAppAndOsLogs.Count:N0} logs, {_deepScan.JunkCandidates.Count:N0} junk/review)"
            : (_fullScan is not null
                ? $"   Last scanned {_fullScan.CompletedAt:HH:mm:ss} • {_fullScan.Bottlenecks.Count} finding(s)"
                : (_deepScan is not null
                    ? $"   Deep scanned {_deepScan.ScannedAt:HH:mm:ss} • {_deepScan.AllAppAndOsLogs.Count:N0} logs • {_deepScan.JunkCandidates.Count:N0} junk/review items"
                    : "   100% Built-In Native Engine • Zero Telemetry"));
        badgeRow.Children.Add(MakeBadge(heroBadgeText, _fullScan is null && _deepScan is null ? "#0B2440" : "#082C22", _fullScan is null && _deepScan is null ? "#7DD3FC" : "#34D399"));
        badgeRow.Children.Add(new TextBlock
        {
            Text = heroMetaText,
            FontSize = 11.2, Foreground = BrushHex("#94A3B8"), VerticalAlignment = VerticalAlignment.Center
        });
        scanInfo.Children.Add(badgeRow);
        scanInfo.Children.Add(new TextBlock
        {
            Text = "Full Windows System Diagnostics & Optimization",
            FontSize = 20, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC")
        });
        scanInfo.Children.Add(new TextBlock
        {
            Text = "Scans hardware specs, storage SMART health, slow-system bottlenecks, every Windows Event Log & third-party log file, Junk Cleaner reclaimable bloat, Gaming Readiness, drivers, and Lynis-style security posture in one safe read-only pass.",
            FontSize = 12, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
        });
        if (_isScanning)
        {
            _dashboardScanBar = new System.Windows.Controls.ProgressBar { Style = (Style)FindResource("AnimatedProgressBar"), Value = Math.Clamp(_scanProgressPct, 0, 100), Maximum = 100, Height = 10, Margin = new Thickness(0, 10, 0, 4) };
            _dashboardScanStage = new TextBlock { Text = _scanStageText, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#38BDF8"), TextTrimming = TextTrimming.CharacterEllipsis };
            scanInfo.Children.Add(_dashboardScanBar);
            scanInfo.Children.Add(_dashboardScanStage);
        }
        else
        {
            _dashboardScanBar = null;
            _dashboardScanStage = null;
        }
        Grid.SetColumn(scanInfo, 0);
        heroScanGrid.Children.Add(scanInfo);

        var scanBtnStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var scanBtn = MakeBtn(_isScanning ? "Scanning System..." : "  SCAN WHOLE SYSTEM (~26s)  ", async (_, _) =>
        {
            await RunWholeSystemScanInteractiveAsync();
        }, "HeroScanButton", new Thickness(0, 0, 0, 8));
        scanBtn.IsEnabled = !_isScanning;
        scanBtn.MinWidth = 258;
        scanBtn.MinHeight = 56;
        scanBtnStack.Children.Add(scanBtn);

        var deepBtn = MakeBtn(_isScanning ? "Scanning..." : "Deep Scan ALL Drives & Apps", async (_, _) =>
        {
            await RunDeepAllDriveScanInteractiveAsync(navigateAfter: null);
        }, "SecondaryButton", new Thickness(0));
        deepBtn.IsEnabled = !_isScanning;
        deepBtn.MinWidth = 258;
        deepBtn.Padding = new Thickness(14, 7, 14, 7);
        deepBtn.FontSize = 11.8;
        deepBtn.ToolTip = "Uncapped recursive scan across EVERY fixed drive & directory for all Windows logs, installed-app logs, and unnecessary junk (skips reparse points & cloud placeholders)";
        scanBtnStack.Children.Add(deepBtn);

        Grid.SetColumn(scanBtnStack, 1);
        heroScanGrid.Children.Add(scanBtnStack);
        PageHost.Children.Add(MakeCard(heroScanGrid, hero: true));

        // Alerts
        if (_snapshot.PendingReboot)
        {
            PageHost.Children.Add(MakeInfoBanner(
                $"Pending Windows Reboot Detected: {string.Join("; ", _snapshot.PendingRebootReasons)}. Windows Update cleanup is automatically guarded until you restart.",
                "#2D1E08", "#F59E0B", "#FDE68A"));
        }
        foreach (var low in _snapshot.Drives.Where(d => d.IsLowSpace))
        {
            PageHost.Children.Add(MakeInfoBanner(
                $"SSD Low-Space Alert on {low.Root}: Only {low.FreeGb:N1} GB ({low.FreePercent:N1}%) free. Keep >=15% free to prevent write slowdown & GC wear.",
                "#331016", "#EF4444", "#FECACA"));
        }

        // 2. 4-Pillar Scoreboard Card
        var scoreGrid = new Grid();
        scoreGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
        scoreGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var gradeStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        var topRow = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
        topRow.Children.Add(MakeBadge($"GRADE {scores.Grade}", "#082C22", "#34D399", "#10B981"));
        topRow.Children.Add(new TextBlock { Text = "  HEALTH INDEX", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = BrushHex("#7DD3FC"), VerticalAlignment = VerticalAlignment.Center });
        gradeStack.Children.Add(topRow);
        gradeStack.Children.Add(new TextBlock { Text = $"{scores.OverallScore} / 100", FontSize = 36, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 4, 0, 4) });
        gradeStack.Children.Add(new TextBlock { Text = scores.Summary, FontSize = 11.8, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(gradeStack, 0);
        scoreGrid.Children.Add(gradeStack);

        var gauges = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, VerticalAlignment = VerticalAlignment.Center };
        gauges.Children.Add(new RadialGauge { Value = scores.PerformanceScore, Label = "PERFORMANCE", AccentColor = "#00B4FF" });
        gauges.Children.Add(new RadialGauge { Value = scores.CleanlinessScore, Label = "CLEANLINESS", AccentColor = "#38BDF8" });
        gauges.Children.Add(new RadialGauge { Value = scores.SecurityScore, Label = "HARDENING INDEX", AccentColor = scores.SecurityScore >= 75 ? "#10B981" : "#F59E0B" });
        gauges.Children.Add(new RadialGauge { Value = scores.GamingReadyScore, Label = "GAMING READY", AccentColor = "#34D399" });
        Grid.SetColumn(gauges, 1);
        scoreGrid.Children.Add(gauges);
        PageHost.Children.Add(MakeCard(scoreGrid));

        // 3. 4 Structured KPI Summary Tiles (clickable deep-links!)
        var kpiRow = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 14) };
        kpiRow.Children.Add(MakeKpiTile("RECLAIMABLE JUNK",
            _fullScan is not null || _estimatedReclaimBytes > 0 || _deepScan is not null
                ? $"{((_estimatedReclaimBytes / (1024d * 1024d)) + (_deepScan?.TotalSafeJunkMb ?? 0)):N1} MB"
                : "Run Scan",
            _deepScan is not null
                ? $"Quick {_estimatedReclaimBytes / (1024d * 1024d):N0} MB + Deep {_deepScan.TotalSafeJunkMb:N0} MB"
                : "Junk Cleaner caches & temp",
            "#38BDF8", "Cleaner", new Thickness(0, 0, 10, 0)));
        kpiRow.Children.Add(MakeKpiTile("WINDOWS & 3RD-PARTY LOGS",
            _logsSummary is not null
                ? $"{_logsSummary.EnabledEventLogs}/{_logsSummary.TotalEventLogs} ON"
                : (_deepScan is not null ? $"{_deepScan.AllAppAndOsLogs.Count:N0} Logs" : "Run Scan"),
            _deepScan is not null
                ? $"{_deepScan.AllAppAndOsLogs.Count:N0} all-drive logs ({_deepScan.TotalLogsMb:N0} MB)"
                : (_logsSummary is not null ? $"{_logsSummary.TotalEventLogMb:N0} MB evtx • {_logsSummary.ThirdPartyLogFiles.Count} disk logs" : "Manage Event Logs"),
            "#7DD3FC", "Logs", new Thickness(0, 0, 10, 0)));
        kpiRow.Children.Add(MakeKpiTile("SLOW-PC BOTTLENECKS",
            _fullScan is not null ? $"{_fullScan.Bottlenecks.Count(b => b.Severity is "CRITICAL" or "HIGH" or "MEDIUM")} Found" : "Run Scan",
            _fullScan is not null ? $"{_fullScan.Bottlenecks.Count(b => b.Severity == "CRITICAL")} critical • {_fullScan.Bottlenecks.Count(b => b.Severity == "HIGH")} high" : "Diagnostics pending",
            _fullScan is not null && _fullScan.Bottlenecks.Any(b => b.Severity == "CRITICAL") ? "#F87171" : "#FBBF24", "Optimizer", new Thickness(0, 0, 10, 0)));
        kpiRow.Children.Add(MakeKpiTile("DRIVERS & SECURITY",
            _drivers is not null ? $"{_drivers.Drivers.Count(d => d.NeedsAttention)} Driver Rev." : "Run Scan",
            _security is not null ? $"Hardening {_security.SecurityScore}/100 ({_security.PostureGrade})" : "Lynis-style SOC audit",
            "#34D399", "Security", new Thickness(0)));
        PageHost.Children.Add(kpiRow);

        // 3B. FULL ALL-DRIVES DEEP SCAN RESULTS PANEL (stays right on Command Dashboard!)
        if (_deepScan is not null)
            BuildDashboardDeepScanPanel(_deepScan);

        // 4. Structured Slow-System Diagnostics Findings (shown after Whole System Scan!)
        if (_fullScan is not null)
        {
            PageHost.Children.Add(MakeSectionHeader($"Structured System Analysis Findings ({_fullScan.Bottlenecks.Count})", "Slow-System Bottlenecks, Logs & Security Posture"));
            foreach (var b in _fullScan.Bottlenecks)
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                var tr = new WrapPanel();
                tr.Children.Add(MakeSeverityBadge(b.Severity));
                var areaB = MakeBadge(b.Area.ToUpperInvariant(), "#0B2440", "#7DD3FC", "#1E3A5F");
                areaB.Margin = new Thickness(6, 0, 8, 0);
                tr.Children.Add(areaB);
                tr.Children.Add(new TextBlock { Text = b.Issue, FontSize = 12.8, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#F8FAFC"), VerticalAlignment = VerticalAlignment.Center });
                sp.Children.Add(tr);
                sp.Children.Add(new TextBlock { Text = $"Detected: {b.CurrentValue}   •   Fix: {b.Recommendation}", FontSize = 11.4, Foreground = BrushHex("#94A3B8"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                Grid.SetColumn(sp, 0);
                g.Children.Add(sp);

                if (b.TargetPage != "Dashboard")
                {
                    var openBtn = MakeBtn($"Open {b.TargetPage}", (_, _) => NavigateToPage(b.TargetPage), "SecondaryButton", new Thickness(0));
                    openBtn.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetColumn(openBtn, 1);
                    g.Children.Add(openBtn);
                }
                PageHost.Children.Add(MakeCard(g, margin: new Thickness(0, 0, 0, 7)));
            }
        }

        // 5. Live CPU & RAM Sparklines
        var teleGrid = new Grid { Margin = new Thickness(0, 6, 0, 14) };
        teleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        teleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        teleGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var cpuStack = new StackPanel();
        var cpuHdr = new Grid();
        cpuHdr.Children.Add(new TextBlock { Text = "LIVE CPU UTILIZATION", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = BrushHex("#7DD3FC") });
        _liveCpuText = new TextBlock { Text = $"{(_cpuHistory.LastOrDefault()):N1}%", FontSize = 14, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        cpuHdr.Children.Add(_liveCpuText);
        cpuStack.Children.Add(cpuHdr);
        cpuStack.Children.Add(new TextBlock { Text = $"{_snapshot.CpuName} ({_snapshot.LogicalCores} logical cores)", FontSize = 11, Foreground = BrushHex("#64748B"), Margin = new Thickness(0, 2, 0, 8) });
        _cpuSpark = new SparklineChart { Height = 68, StrokeHex = "#00B4FF", FillHex = "#2400B4FF" };
        _cpuSpark.SeedValues(_cpuHistory);
        cpuStack.Children.Add(_cpuSpark);
        var cpuCard = MakeCard(cpuStack, margin: new Thickness(0));
        Grid.SetColumn(cpuCard, 0);
        teleGrid.Children.Add(cpuCard);

        var ramStack = new StackPanel();
        var ramHdr = new Grid();
        ramHdr.Children.Add(new TextBlock { Text = "LIVE MEMORY (RAM)", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = BrushHex("#34D399") });
        _liveRamText = new TextBlock { Text = $"{_snapshot.RamUsedPercent:N1}% ({_snapshot.TotalRamGb - _snapshot.AvailableRamGb:N1}/{_snapshot.TotalRamGb:N1} GB)", FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        ramHdr.Children.Add(_liveRamText);
        ramStack.Children.Add(ramHdr);
        ramStack.Children.Add(new TextBlock { Text = $"Available: {_snapshot.AvailableRamGb:N1} GB • Power Plan: {_snapshot.ActivePowerPlanName}", FontSize = 11, Foreground = BrushHex("#64748B"), Margin = new Thickness(0, 2, 0, 8) });
        _ramSpark = new SparklineChart { Height = 68, StrokeHex = "#10B981", FillHex = "#2410B981" };
        _ramSpark.SeedValues(_ramHistory);
        ramStack.Children.Add(_ramSpark);
        var openRamBtn = MakeBtn("Open RAM Cleaner", (_, _) => NavigateToPage("RamCleaner"), "SecondaryButton", new Thickness(0, 8, 0, 0));
        openRamBtn.Padding = new Thickness(10, 4, 10, 4);
        openRamBtn.FontSize = 11.2;
        openRamBtn.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        ramStack.Children.Add(openRamBtn);
        var ramCard = MakeCard(ramStack, margin: new Thickness(0));
        Grid.SetColumn(ramCard, 2);
        teleGrid.Children.Add(ramCard);
        PageHost.Children.Add(teleGrid);

        // 6. Hardware Specifications & Storage Health Row
        var infoGrid = new Grid();
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        infoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sysPanel = new StackPanel();
        sysPanel.Children.Add(MakeSectionHeader("System Specifications"));
        AddKvRow(sysPanel, "Host / OS", $"{_snapshot.HostName} — {_snapshot.OsName} (Build {_snapshot.OsBuild})");
        AddKvRow(sysPanel, "CPU / Cores", $"{_snapshot.CpuName} ({_snapshot.LogicalCores} threads)");
        AddKvRow(sysPanel, "GPU / Driver", $"{_snapshot.GpuName} • v{_snapshot.GpuDriverVersion} ({_snapshot.GpuDriverDate})");
        AddKvRow(sysPanel, "Device Profile", $"{_snapshot.PowerRole} • {_snapshot.Architecture}");
        AddKvRow(sysPanel, "SSD TRIM Status", _snapshot.TrimEnabled ? "Enabled (DisableDeleteNotify=0)" : "Verify Recommended");
        AddKvRow(sysPanel, "Uptime", $"{(int)_snapshot.Uptime.TotalDays}d {_snapshot.Uptime.Hours}h {_snapshot.Uptime.Minutes}m");
        var sysCard = MakeCard(sysPanel, margin: new Thickness(0));
        Grid.SetColumn(sysCard, 0);
        infoGrid.Children.Add(sysCard);

        var drvPanel = new StackPanel();
        drvPanel.Children.Add(MakeSectionHeader("Storage Health & <15% SSD Slack"));
        foreach (var d in _snapshot.Drives)
        {
            var usedPct = Math.Clamp(100 - d.FreePercent, 0, 100);
            var barColor = d.IsLowSpace ? "#EF4444" : (d.FreePercent < 25 ? "#F59E0B" : "#10B981");
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            var hdr = new Grid();
            hdr.Children.Add(new TextBlock { Text = $"{d.Root} ({d.Label}) • {d.FileSystem}", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#E2E8F0") });
            hdr.Children.Add(new TextBlock { Text = $"{d.FreeGb:N1} GB free / {d.TotalGb:N1} GB ({d.FreePercent:N1}%)", FontSize = 11.5, Foreground = BrushHex(d.IsLowSpace ? "#F87171" : "#94A3B8"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right });
            row.Children.Add(hdr);
            row.Children.Add(new System.Windows.Controls.ProgressBar { Value = usedPct, Maximum = 100, Height = 7, Margin = new Thickness(0, 4, 0, 0), Foreground = BrushHex(barColor) });
            drvPanel.Children.Add(row);
        }
        foreach (var pd in _snapshot.PhysicalDisks.Take(4))
        {
            drvPanel.Children.Add(new TextBlock
            {
                Text = $"• {pd.FriendlyName} — {pd.MediaType} ({pd.BusType}) • {pd.HealthStatus}",
                FontSize = 11,
                Foreground = BrushHex(pd.HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase) ? "#6EE7B7" : "#FBBF24"),
                Margin = new Thickness(0, 2, 0, 0)
            });
        }
        var drvCard = MakeCard(drvPanel, margin: new Thickness(0));
        Grid.SetColumn(drvCard, 2);
        infoGrid.Children.Add(drvCard);
        PageHost.Children.Add(infoGrid);
    }

    private void BuildDashboardDeepScanPanel(DeepDriveScanResult ds)
    {
        var safeLogCount = ds.AllAppAndOsLogs.Count(l => l.IsSafeToClean);
        var protLogCount = ds.AllAppAndOsLogs.Count - safeLogCount;
        var safeJunkCount = ds.JunkCandidates.Count(j => j.IsSafeToClean);
        var reviewJunkCount = ds.JunkCandidates.Count - safeJunkCount;

        PageHost.Children.Add(MakeSectionHeader(
            $"Deep All-Drives Scan Results ({(ds.WasCancelled ? "Partial / Cancelled" : "Complete")})",
            $"Scanned {ds.DirectoriesScanned:N0} dirs & {ds.FilesInspected:N0} files in {TimeEstimateHelper.FormatDuration(ds.Duration)}"));

        var outer = new StackPanel();

        // Coverage Telemetry Pills
        var stats = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        stats.Children.Add(MakeBadge($"DRIVES: {string.Join(", ", ds.DrivesScanned.Select(d => d.TrimEnd('\\')))}", "#0B2440", "#7DD3FC"));
        stats.Children.Add(new Border { Width = 6 });
        stats.Children.Add(MakeBadge($"DIRS: {ds.DirectoriesScanned:N0}", "#0B2440", "#38BDF8"));
        stats.Children.Add(new Border { Width = 6 });
        stats.Children.Add(MakeBadge($"FILES: {ds.FilesInspected:N0}", "#0B2440", "#38BDF8"));
        stats.Children.Add(new Border { Width = 6 });
        stats.Children.Add(MakeBadge($"INSTALLED APPS: {ds.InstalledApps.Count:N0}", "#082C22", "#34D399"));
        stats.Children.Add(new Border { Width = 6 });
        stats.Children.Add(MakeBadge($"ACL / EXCLUDED SKIP: {ds.InaccessibleOrSkipped:N0}", "#1E293B", "#94A3B8"));
        stats.Children.Add(new Border { Width = 6 });
        stats.Children.Add(MakeBadge($"REPARSE / CLOUD SKIP: {ds.ReparseOrCloudSkipped:N0}", "#1E293B", "#94A3B8"));
        outer.Children.Add(stats);

        // 4 Summary Breakdown Tiles
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, 12) };
        cards.Children.Add(MakeDeepSummaryBox("ALL APP & WINDOWS LOGS", $"{ds.AllAppAndOsLogs.Count:N0} files", $"{ds.TotalLogsMb:N1} MB • {ds.DistinctAppsWithLogs} apps/OS", "#38BDF8", new Thickness(0, 0, 8, 0)));
        cards.Children.Add(MakeDeepSummaryBox("SAFE LOGS TO CLEAN", $"{safeLogCount:N0} files", $"{ds.TotalSafeLogsMb:N1} MB • {protLogCount:N0} protected", "#34D399", new Thickness(0, 0, 8, 0)));
        cards.Children.Add(MakeDeepSummaryBox("SAFE EXTRA JUNK", $"{safeJunkCount:N0} files", $"{ds.TotalSafeJunkMb:N1} MB (>24h stale)", "#7DD3FC", new Thickness(0, 0, 8, 0)));
        cards.Children.Add(MakeDeepSummaryBox("REVIEW / ADVISORY", $"{reviewJunkCount:N0} items", $"{ds.TotalReviewJunkMb:N1} MB (never auto-deleted)", "#FBBF24", new Thickness(0)));
        outer.Children.Add(cards);

        // 2-Column Ranked Breakdown (Top Log Apps + Junk Categories)
        var split = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var logBreak = new StackPanel();
        logBreak.Children.Add(new TextBlock { Text = "TOP INSTALLED APPS & OS BY LOG SIZE", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#7DD3FC"), Margin = new Thickness(0, 0, 0, 8) });
        var topApps = ds.AllAppAndOsLogs
            .GroupBy(l => l.SourceApp, StringComparer.OrdinalIgnoreCase)
            .Select(g => new { App = g.Key, Mb = g.Sum(x => x.SizeMb), Cnt = g.Count() })
            .OrderByDescending(x => x.Mb)
            .Take(8)
            .ToList();
        var maxAppMb = Math.Max(1.0, topApps.FirstOrDefault()?.Mb ?? 1.0);
        if (topApps.Count == 0)
            logBreak.Children.Add(new TextBlock { Text = "No log files discovered.", FontSize = 11.5, Foreground = BrushHex("#94A3B8") });
        foreach (var a in topApps)
        {
            var item = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var g = new Grid();
            g.Children.Add(new TextBlock { Text = a.App, FontSize = 11.5, Foreground = BrushHex("#E2E8F0"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 130, 0) });
            g.Children.Add(new TextBlock { Text = $"{a.Mb:N1} MB ({a.Cnt:N0})", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex("#38BDF8"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right });
            item.Children.Add(g);
            item.Children.Add(new System.Windows.Controls.ProgressBar { Value = a.Mb, Maximum = maxAppMb, Height = 5, Margin = new Thickness(0, 2, 0, 0), Foreground = BrushHex("#00B4FF") });
            logBreak.Children.Add(item);
        }
        Grid.SetColumn(logBreak, 0);
        split.Children.Add(logBreak);

        var junkBreak = new StackPanel();
        junkBreak.Children.Add(new TextBlock { Text = "DEEP JUNK & REVIEW BREAKDOWN BY CATEGORY", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#34D399"), Margin = new Thickness(0, 0, 0, 8) });
        var junkCats = ds.JunkCandidates
            .GroupBy(j => new { j.Category, j.SafetyTier })
            .Select(g => new { g.Key.Category, g.Key.SafetyTier, Mb = g.Sum(x => x.SizeMb), Cnt = g.Count() })
            .OrderByDescending(x => x.SafetyTier == "SAFE")
            .ThenByDescending(x => x.Mb)
            .Take(8)
            .ToList();
        var maxJunkMb = Math.Max(1.0, junkCats.FirstOrDefault()?.Mb ?? 1.0);
        if (junkCats.Count == 0)
            junkBreak.Children.Add(new TextBlock { Text = "No extra deep-scan junk or review leftovers found.", FontSize = 11.5, Foreground = BrushHex("#6EE7B7") });
        foreach (var jc in junkCats)
        {
            var isSafe = jc.SafetyTier == "SAFE";
            var item = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var g = new Grid();
            g.Children.Add(new TextBlock { Text = $"[{jc.SafetyTier}] {jc.Category}", FontSize = 11.5, Foreground = BrushHex("#E2E8F0"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 125, 0) });
            g.Children.Add(new TextBlock { Text = $"{jc.Mb:N1} MB ({jc.Cnt:N0})", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = BrushHex(isSafe ? "#34D399" : "#FBBF24"), HorizontalAlignment = System.Windows.HorizontalAlignment.Right });
            item.Children.Add(g);
            item.Children.Add(new System.Windows.Controls.ProgressBar { Value = jc.Mb, Maximum = maxJunkMb, Height = 5, Margin = new Thickness(0, 2, 0, 0), Foreground = BrushHex(isSafe ? "#10B981" : "#F59E0B") });
            junkBreak.Children.Add(item);
        }
        Grid.SetColumn(junkBreak, 2);
        split.Children.Add(junkBreak);
        outer.Children.Add(split);

        // Top 6 Largest Individual Deep Scan Findings (Logs + Safe Junk + Review)
        var topItems = ds.AllAppAndOsLogs
            .Select(l => new { Tag = l.IsSafeToClean ? "LOG-SAFE" : "LOG-PROT", Name = l.FileName, Source = l.SourceApp, Drive = l.FullPath.Length >= 3 ? l.FullPath[..3] : "", l.SizeMb, l.FullPath, Color = l.IsSafeToClean ? "#38BDF8" : "#94A3B8" })
            .Concat(ds.JunkCandidates.Select(j => new { Tag = j.SafetyTier == "SAFE" ? "JUNK-SAFE" : "REVIEW", Name = j.FileName, Source = j.Category, Drive = j.DriveRoot, j.SizeMb, j.FullPath, Color = j.SafetyTier == "SAFE" ? "#34D399" : "#FBBF24" }))
            .OrderByDescending(x => x.SizeMb)
            .Take(6)
            .ToList();
        if (topItems.Count > 0)
        {
            var topPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            topPanel.Children.Add(new TextBlock { Text = "LARGEST INDIVIDUAL DEEP-SCAN ITEMS (HOVER FOR FULL PATH)", FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#94A3B8"), Margin = new Thickness(0, 0, 0, 6) });
            foreach (var ti in topItems)
            {
                var rg = new Grid { Margin = new Thickness(0, 2, 0, 2), ToolTip = ti.FullPath };
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
                rg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });

                var bBg = ti.Tag switch { "JUNK-SAFE" => "#082C22", "REVIEW" => "#2D1E08", "LOG-SAFE" => "#0B2440", _ => "#1E293B" };
                var badge = MakeBadge(ti.Tag, bBg, ti.Color);
                badge.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
                Grid.SetColumn(badge, 0);
                rg.Children.Add(badge);

                var nm = new TextBlock { Text = $"{ti.Name} ({ti.Drive.TrimEnd('\\')})", FontSize = 11.3, Foreground = BrushHex("#E2E8F0"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0) };
                Grid.SetColumn(nm, 1);
                rg.Children.Add(nm);

                var src = new TextBlock { Text = ti.Source, FontSize = 10.8, Foreground = BrushHex("#94A3B8"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                Grid.SetColumn(src, 2);
                rg.Children.Add(src);

                var sz = new TextBlock { Text = $"{ti.SizeMb:N1} MB", FontSize = 11.2, FontWeight = FontWeights.SemiBold, Foreground = BrushHex(ti.Color), HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(sz, 3);
                rg.Children.Add(sz);

                topPanel.Children.Add(rg);
            }
            outer.Children.Add(topPanel);
        }

        // Action Row
        var actions = new WrapPanel();
        actions.Children.Add(MakeBtn("View All App & OS Logs", (_, _) =>
        {
            _logsTab = "DiskLogs";
            NavigateToPage("Logs");
        }, "PrimaryButton", new Thickness(0, 0, 8, 4)));
        actions.Children.Add(MakeBtn("Open Deep Junk Cleaner", (_, _) => NavigateToPage("Cleaner"), "SecondaryButton", new Thickness(0, 0, 8, 4)));
        actions.Children.Add(MakeBtn("Export Deep Scan (CSV)", async (_, _) =>
        {
            var sfd = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Full All-Drives Deep Scan CSV",
                FileName = $"WSOC_DeepScan_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmm}.csv",
                Filter = "CSV (*.csv)|*.csv"
            };
            if (sfd.ShowDialog() != true) return;
            await Wsoc.Core.Engines.DeepDriveScannerService.ExportDeepScanCsvAsync(ds, sfd.FileName);
            _sound.PlaySuccess();
            System.Windows.MessageBox.Show($"Deep Scan exported ({ds.AllAppAndOsLogs.Count:N0} logs + {ds.JunkCandidates.Count:N0} junk items) to:\n{sfd.FileName}", "Deep Scan Exported", MessageBoxButton.OK, MessageBoxImage.Information);
        }, "SecondaryButton", new Thickness(0, 0, 8, 4)));
        actions.Children.Add(MakeBtn("Re-Run Deep Scan", async (_, _) => await RunDeepAllDriveScanInteractiveAsync(navigateAfter: null), "SecondaryButton", new Thickness(0, 0, 0, 4)));
        outer.Children.Add(actions);

        PageHost.Children.Add(MakeCard(outer, hero: true));
    }

    private static Border MakeDeepSummaryBox(string label, string value, string sub, string hex, Thickness margin) => new()
    {
        Background = BrushHex("#09162B"),
        BorderBrush = BrushHex("#1E3A5F"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(9),
        Padding = new Thickness(12, 9, 12, 9),
        Margin = margin,
        Child = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = label, FontSize = 9.5, FontWeight = FontWeights.Bold, Foreground = BrushHex("#64748B") },
                new TextBlock { Text = value, FontSize = 17.5, FontWeight = FontWeights.Bold, Foreground = BrushHex(hex), Margin = new Thickness(0, 2, 0, 1) },
                new TextBlock { Text = sub, FontSize = 10.6, Foreground = BrushHex("#94A3B8"), TextTrimming = TextTrimming.CharacterEllipsis }
            }
        }
    };

    private Border MakeKpiTile(string label, string bigVal, string sub, string valHex, string targetPage, Thickness margin)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label, FontSize = 10, FontWeight = FontWeights.Bold, Foreground = BrushHex("#64748B") });
        sp.Children.Add(new TextBlock { Text = bigVal, FontSize = 21, FontWeight = FontWeights.Bold, Foreground = BrushHex(valHex), Margin = new Thickness(0, 4, 0, 2) });
        sp.Children.Add(new TextBlock { Text = sub, FontSize = 11, Foreground = BrushHex("#94A3B8"), TextTrimming = TextTrimming.CharacterEllipsis });
        var btn = new System.Windows.Controls.Button
        {
            Content = sp,
            Style = (Style)FindResource("KpiTileButton"),
            Margin = margin,
            Cursor = (_sound.RocketCursorEnabled && _rocketBoostCursor is not null) ? _rocketBoostCursor : System.Windows.Input.Cursors.Hand
        };
        btn.Click += (_, _) => NavigateToPage(targetPage);
        return new Border { Child = btn };
    }

    private static void AddKvRow(System.Windows.Controls.Panel panel, string key, string value)
    {
        var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var k = new TextBlock { Text = key, FontSize = 11.5, Foreground = BrushHex("#64748B"), FontWeight = FontWeights.SemiBold };
        var v = new TextBlock { Text = value, FontSize = 11.6, Foreground = BrushHex("#E2E8F0"), TextWrapping = TextWrapping.Wrap };
        Grid.SetColumn(v, 1);
        g.Children.Add(k);
        g.Children.Add(v);
        panel.Children.Add(g);
    }
}
