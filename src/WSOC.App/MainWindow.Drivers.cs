using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.App;

public partial class MainWindow
{
    private string _driverFilter = "";

    private void BuildDriversView()
    {
        var bar = new WrapPanel();
        bar.Children.Add(MakeBtn("Refresh Driver Inventory (~12s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Querying Signed PnP Drivers & Error Codes", async ct => { _drivers = await _wsoc.Drivers.AuditDriversAsync(false, ct); _sound.PlaySuccess(); RenderCurrentPage(); }, estimatedSeconds: 12);
        }, "PrimaryButton"));
        bar.Children.Add(MakeBtn("Scan Windows Update (~30s)", async (_, _) =>
        {
            _sound.PlayScanStart();
            await RunBusyAsync("Scanning Windows Update (Official WHQL)", async (ct, prog) =>
            {
                prog.Report(new TaskProgressReport(20, "Connecting to Windows Update Agent (Microsoft.Update.Session)..."));
                _drivers = await _wsoc.Drivers.AuditDriversAsync(scanWindowsUpdate: true, ct);
                _lastDriversBanner = _drivers.WindowsUpdateScanStatus;
                _sound.PlaySuccess();
                RenderCurrentPage();
            }, estimatedSeconds: 30);
        }));
        bar.Children.Add(MakeBtn("Optional Driver Updates (OS)", (_, _) => ProcessRunner.TryLaunchUri("ms-settings:windowsupdate-optionalupdates")));
        bar.Children.Add(MakeBtn("Backup All OEM Drivers (~60s)", async (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = "Select Folder to Export Third-Party Driver Backup" };
            if (dlg.ShowDialog() != true) return;
            _sound.PlayScanStart();
            await RunBusyAsync("Exporting Third-Party Drivers (pnputil)", async ct =>
            {
                var r = await _wsoc.Drivers.ExportDriverBackupAsync(dlg.FolderName, ct);
                _lastDriversBanner = r.Message;
                if (r.Succeeded) _sound.PlaySuccess(); else _sound.PlayWarning();
                RenderCurrentPage();
            }, estimatedSeconds: 60);
        }));
        bar.Children.Add(MakeBtn("Open Device Manager", (_, _) => ProcessRunner.TryOpenPath("devmgmt.msc")));
        PageHost.Children.Add(MakeCard(bar));

        if (!string.IsNullOrWhiteSpace(_lastDriversBanner))
            PageHost.Children.Add(MakeInfoBanner(_lastDriversBanner, "#082C22", "#10B981", "#A7F3D0"));

        if (_drivers is null)
        {
            PageHost.Children.Add(MakeInfoBanner("Click 'Refresh Driver Inventory' to inspect signed GPU, Network, Audio, Storage, Chipset, and USB drivers safely."));
            return;
        }

        // Vendor Official Portals
        PageHost.Children.Add(MakeSectionHeader("Official GPU & Chipset Vendor Portals", "Zero Third-Party Driver Scams — Direct Verified HTTPS Only"));
        var portalGrid = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        portalGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        portalGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        portalGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        portalGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        portalGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (var i = 0; i < _drivers.VendorPortals.Count && i < 3; i++)
        {
            var vp = _drivers.VendorPortals[i];
            var active = !vp.DetectedGpu.Equals("Not detected", StringComparison.OrdinalIgnoreCase);
            var sp = new StackPanel();
            var hdr = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            hdr.Children.Add(new TextBlock { Text = vp.Vendor, FontSize = 15, FontWeight = FontWeights.Bold, Foreground = BrushHex("#F8FAFC"), Margin = new Thickness(0, 0, 8, 0) });
            hdr.Children.Add(active ? MakeBadge("DETECTED", "#082C22", "#34D399", "#10B981") : MakeBadge("NOT PRESENT", "#1E293B", "#94A3B8", "#334155"));
            sp.Children.Add(hdr);
            sp.Children.Add(new TextBlock { Text = vp.DetectedGpu, FontSize = 11.5, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 4) });
            sp.Children.Add(new TextBlock { Text = $"{vp.OfficialAppName}: {(vp.IsAppInstalled ? "Installed" : "Not Installed")}", FontSize = 11, Foreground = BrushHex(vp.IsAppInstalled ? "#34D399" : "#94A3B8"), Margin = new Thickness(0, 0, 0, 10) });
            var bRow = new WrapPanel();
            bRow.Children.Add(MakeBtn("Official Driver Page", (_, _) => ProcessRunner.TryLaunchUri(vp.OfficialDownloadUrl), "SecondaryButton", new Thickness(0, 0, 6, 4)));
            if (!vp.IsAppInstalled && !string.IsNullOrEmpty(vp.WingetId))
            {
                bRow.Children.Add(MakeBtn("Get Official App", async (_, _) =>
                {
                    _sound.PlayScanStart();
                    await RunBusyAsync($"Installing {vp.OfficialAppName}", async ct =>
                    {
                        var res = await _wsoc.Drivers.InstallWingetPackageAsync(vp.WingetId, ct);
                        _lastDriversBanner = res.Message;
                        if (res.Succeeded)
                        {
                            _drivers = await _wsoc.Drivers.AuditDriversAsync(false, ct);
                            _sound.PlaySuccess();
                        }
                        else _sound.PlayWarning();
                        RenderCurrentPage();
                    }, estimatedSeconds: 60);
                }, "SecondaryButton", new Thickness(0, 0, 0, 4)));
            }
            sp.Children.Add(bRow);
            var card = MakeCard(sp, margin: new Thickness(0));
            Grid.SetColumn(card, i * 2);
            portalGrid.Children.Add(card);
        }
        PageHost.Children.Add(portalGrid);

        // Windows Update Driver Scan Status
        PageHost.Children.Add(MakeInfoBanner($"Windows Update Driver Scan: {_drivers.WindowsUpdateScanStatus}"));
        if (_drivers.AvailableWindowsUpdates.Count > 0)
        {
            var wuDg = new DataGrid { Height = 160, Margin = new Thickness(0, 0, 0, 14), ItemsSource = _drivers.AvailableWindowsUpdates };
            wuDg.Columns.Add(new DataGridTextColumn { Header = "Class", Binding = new System.Windows.Data.Binding("DriverClass"), Width = 110 });
            wuDg.Columns.Add(new DataGridTextColumn { Header = "Driver Title", Binding = new System.Windows.Data.Binding("Title"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            wuDg.Columns.Add(new DataGridTextColumn { Header = "Date", Binding = new System.Windows.Data.Binding("DriverVerDate"), Width = 100 });
            wuDg.Columns.Add(new DataGridTextColumn { Header = "Size (MB)", Binding = new System.Windows.Data.Binding("MaxSizeMb"), Width = 90 });
            PageHost.Children.Add(wuDg);
        }

        // Filter & Signed Driver Table
        var attn = _drivers.Drivers.Count(d => d.NeedsAttention);
        var fltRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        fltRow.Children.Add(MakeSectionHeader($"Installed Signed Drivers ({_drivers.Drivers.Count} total, {attn} needing review, {_drivers.OemPackages.Count} OEM store packages)"));
        var searchStack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        searchStack.Children.Add(new TextBlock { Text = "Filter:", FontSize = 11.5, Foreground = BrushHex("#94A3B8"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var searchBox = new System.Windows.Controls.TextBox
        {
            Style = (Style)FindResource("DarkTextBox"),
            Width = 220,
            Text = _driverFilter,
            ToolTip = "Filter by device, class, provider, or INF..."
        };
        searchStack.Children.Add(searchBox);
        var dg = new DataGrid { Height = 340 };
        dg.Columns.Add(new DataGridTextColumn { Header = "Class", Binding = new System.Windows.Data.Binding("DeviceClass"), Width = 86 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Device Name", Binding = new System.Windows.Data.Binding("DeviceName"), Width = new DataGridLength(1.8, DataGridLengthUnitType.Star), ElementStyle = MakeEllipsisTooltipStyle("DeviceName") });
        dg.Columns.Add(new DataGridTextColumn { Header = "Provider", Binding = new System.Windows.Data.Binding("Provider"), Width = 140, ElementStyle = MakeEllipsisTooltipStyle("Provider") });
        dg.Columns.Add(new DataGridTextColumn { Header = "Version", Binding = new System.Windows.Data.Binding("DriverVersion"), Width = 112 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Date", Binding = new System.Windows.Data.Binding("DriverDate"), Width = 92 });
        dg.Columns.Add(new DataGridTextColumn { Header = "INF", Binding = new System.Windows.Data.Binding("InfName"), Width = 84 });
        dg.Columns.Add(new DataGridTextColumn { Header = "Status / Advisory", Binding = new System.Windows.Data.Binding("AttentionReason"), Width = new DataGridLength(1.6, DataGridLengthUnitType.Star), ElementStyle = MakeEllipsisTooltipStyle("AttentionReason") });

        void ApplyFilter()
        {
            var q = searchBox.Text.Trim();
            _driverFilter = q;
            dg.ItemsSource = string.IsNullOrEmpty(q)
                ? _drivers.Drivers
                : _drivers.Drivers.Where(d => $"{d.DeviceName} {d.DeviceClass} {d.Provider} {d.InfName} {d.AttentionReason}".Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        searchBox.TextChanged += (_, _) => ApplyFilter();
        ApplyFilter();
        fltRow.Children.Add(searchStack);
        PageHost.Children.Add(fltRow);
        PageHost.Children.Add(dg);

        // Clean GPU Driver Upgrade Guide
        var guide = new StackPanel();
        guide.Children.Add(MakeSectionHeader("Clean GPU Driver Upgrade Safety Checklist"));
        guide.Children.Add(new TextBlock
        {
            Text = "1. Export your current driver backup above (or create a System Restore Point in Repair & Backup Vault).\n" +
                   "2. Download the latest WHQL driver directly from NVIDIA, AMD, or Intel official HTTPS pages.\n" +
                   "3. Only when switching GPU vendors or fixing persistent driver crashes, use Display Driver Uninstaller (DDU) in Safe Mode.\n" +
                   "4. After installing, revisit Gaming Ready to verify Monitor Refresh Rate (Hz), HAGS, and VRR were not reset to defaults.",
            FontSize = 12, Foreground = BrushHex("#CBD5E1"), TextWrapping = TextWrapping.Wrap, LineHeight = 20
        });
        PageHost.Children.Add(MakeCard(guide, margin: new Thickness(0, 14, 0, 0)));
    }

    private static Style MakeEllipsisTooltipStyle(string propName)
    {
        var st = new Style(typeof(TextBlock));
        st.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        st.Setters.Add(new Setter(ToolTipProperty, new System.Windows.Data.Binding(propName)));
        return st;
    }
}
