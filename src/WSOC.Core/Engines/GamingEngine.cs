using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Enterprise-safe Gaming Ready Engine:
/// Uses 100% Microsoft-supported, reversible settings (Game Mode, GameDVR off, HAGS,
/// Windowed Game Optimizations, VRR, Display Refresh Rate check, Anti-Cheat preflight,
/// Shader Cache health, Runtime check, and honest VBS/HVCI security trade-off reporting).
/// Never disables Defender, Firewall, or kernel security silently.
/// </summary>
public sealed class GamingEngine
{
    private readonly WsocLogger _logger;
    private readonly BackupVaultService _vault;
    private readonly CleanupEngine _cleanup;

    private static readonly HashSet<string> ProtectedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass",
        "winlogon", "dwm", "explorer", "svchost", "MsMpEng", "SecurityHealthService",
        "NisSrv", "fontdrvhost", "sihost", "ctfmon", "audiodg", "WUDFHost", "vgc", "vgk",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "FACEITService", "WSOC"
    };

    public GamingEngine(WsocLogger logger, BackupVaultService vault, CleanupEngine cleanup)
    {
        _logger = logger;
        _vault = vault;
        _cleanup = cleanup;
    }

    public async Task<GamingAssessment> AssessAsync(SystemSnapshot snapshot, CancellationToken ct = default)
    {
        var gameMode = (ReadDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled") ?? 1) == 1;
        var gameDvrCfg = ReadDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled");
        var appCap = ReadDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled");
        var gameDvrDisabled = (gameDvrCfg == 0) && (appCap == 0);
        var hags = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode") == 2;

        var dxPrefs = ReadString(Registry.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings") ?? "";
        var windowedOpt = dxPrefs.Contains("SwapEffectUpgradeEnable=1", StringComparison.OrdinalIgnoreCase);
        var vrr = dxPrefs.Contains("VRROptimizeEnable=1", StringComparison.OrdinalIgnoreCase);

        var tpmTask = CheckTpm2Async(ct);
        var sbTask = CheckSecureBootAsync(ct);
        var uefiTask = CheckUefiAsync(ct);
        var vbsTask = CheckVbsHvciAsync(ct);
        var runtimesTask = CheckGamingRuntimesAsync(ct);

        await Task.WhenAll(tpmTask, sbTask, uefiTask, vbsTask, runtimesTask).ConfigureAwait(false);

        var displays = DetectDisplays();
        var shaders = InspectShaderCaches();
        var hogs = DetectBackgroundHogs();

        var settings = new List<GamingSettingItem>
        {
            new("GAMEMODE", "Windows Game Mode", "Scheduler",
                gameMode ? "Enabled" : "Disabled", "Enabled",
                gameMode ? CheckStatus.Pass : CheckStatus.Warn, RiskLevel.ZeroRisk, true, false, true,
                "Prioritizes CPU/GPU resources for foreground games and suppresses Windows Update restarts mid-match.",
                "Microsoft-native toggle. Fully reversible."),
            new("GAMEDVR", "Background GameDVR / App Capture", "Overlay",
                gameDvrDisabled ? "Disabled (Low Overhead)" : "Enabled (Recording Buffer Active)", "Disabled",
                gameDvrDisabled ? CheckStatus.Pass : CheckStatus.Warn, RiskLevel.ZeroRisk, true, false, true,
                "Stops background video encoding buffers that consume VRAM, disk writes, and harm 1% low FPS.",
                "Does not prevent manual screenshots or OBS/ShadowPlay recording."),
            new("HAGS", "Hardware-Accelerated GPU Scheduling", "GPU Pipeline",
                hags ? "Enabled (HwSchMode=2)" : "Off / Default", "Enabled (Modern GPUs)",
                hags ? CheckStatus.Pass : CheckStatus.Info, RiskLevel.RequiresReboot, true, true, true,
                "Offloads GPU memory scheduling from CPU to the GPU scheduler; required for DLSS/FSR Frame Generation.",
                "Test on older GPUs; 1-click revertible via Backup Vault."),
            new("WINOPT", "Optimizations for Windowed Games", "Display Latency",
                windowedOpt ? "Enabled" : "Default / Off", "Enabled",
                windowedOpt ? CheckStatus.Pass : CheckStatus.Info, RiskLevel.ZeroRisk, true, false, true,
                "Switches DirectX 10/11 borderless games to modern flip-model presentation to match exclusive fullscreen latency.",
                "Zero stability risk on Windows 11 22H2+."),
            new("VRR", "Variable Refresh Rate (VRR) Support", "Display Latency",
                vrr ? "Enabled" : "Default / Off", "Enabled (G-SYNC / FreeSync)",
                vrr ? CheckStatus.Pass : CheckStatus.Info, RiskLevel.ZeroRisk, true, false, true,
                "Allows Windows to enable VRR dynamically for supported monitors and borderless games.",
                "Requires a VRR-capable monitor."),
            new("POWER", "Power Plan (Device-Aware)", "CPU Boost",
                snapshot.ActivePowerPlanName, snapshot.IsLaptop ? "Balanced (AC when gaming)" : "Ultimate / High Performance",
                (!snapshot.IsLaptop && (snapshot.ActivePowerPlanName.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) ||
                                        snapshot.ActivePowerPlanName.Contains("High", StringComparison.OrdinalIgnoreCase))) ||
                (snapshot.IsLaptop && snapshot.OnAcPower)
                    ? CheckStatus.Pass : CheckStatus.Warn,
                RiskLevel.HardwareAware, true, false, !snapshot.IsLaptop,
                snapshot.IsLaptop
                    ? "Plug your laptop into AC power while gaming for full CPU/GPU turbo clocks."
                    : "Desktop AC profile reduces core-parking latency spikes.",
                "Never forces Ultimate Performance on battery laptops."),
            new("VBS", "Core Isolation / Memory Integrity (HVCI)", "Security Trade-Off",
                vbsTask.Result ? "Enabled (Protected)" : "Disabled (Max Raw CPU)", "Keep Enabled for Security (Advisory)",
                vbsTask.Result ? CheckStatus.Pass : CheckStatus.Info, RiskLevel.AdvisoryOnly, false, true, false,
                "Kernel virtualization security protects against malicious drivers & cheats, with ~0-10% CPU overhead in some CPU-bound games. Required by some anti-cheats.",
                "WSOC NEVER disables HVCI automatically. Inspect via Windows Security if desired.")
        };

        // Calculate Gaming Readiness Score (0-100)
        var score = 50;
        if (gameMode) score += 10;
        if (gameDvrDisabled) score += 10;
        if (hags) score += 8;
        if (windowedOpt) score += 6;
        if (vrr) score += 4;
        if (displays.All(d => d.IsOptimal) && displays.Count > 0) score += 6;
        if (snapshot.TrimEnabled) score += 3;
        if (snapshot.Drives.Any(d => d.Root.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && !d.IsLowSpace)) score += 3;
        if (snapshot.PendingReboot) score -= 8;
        if (snapshot.IsLaptop && !snapshot.OnAcPower) score -= 10;
        score = Math.Clamp(score, 15, 100);

        return new GamingAssessment(
            ReadinessScore: score,
            GameModeEnabled: gameMode,
            GameDvrDisabled: gameDvrDisabled,
            HagsEnabled: hags,
            WindowedOptEnabled: windowedOpt,
            VrrEnabled: vrr,
            Tpm2Ready: tpmTask.Result,
            SecureBootEnabled: sbTask.Result,
            UefiMode: uefiTask.Result,
            VbsHvciEnabled: vbsTask.Result,
            WindowsBuild: snapshot.OsBuild,
            Displays: displays,
            Settings: settings,
            Runtimes: runtimesTask.Result,
            ShaderCaches: shaders,
            BackgroundHogs: hogs,
            AssessedAt: DateTime.Now);
    }

    public async Task<IReadOnlyList<string>> ApplySafeGamingProfileAsync(
        SystemSnapshot snapshot,
        bool includeHags,
        bool includeWindowedAndVrr,
        bool includeDesktopPowerPlan,
        bool pruneStaleShaders,
        bool dryRun,
        CancellationToken ct = default)
    {
        var results = new List<string>();
        _logger.Section("GAMING", "Applying 100% Safe Revertible Gaming Ready Profile");

        if (!dryRun && !snapshot.IsAdmin)
        {
            const string warn = "Standard User mode: HKCU tweaks (Game Mode, GameDVR, Windowed Opt, VRR) apply normally; HKLM keys (HAGS, AllowGameDVR policy) require Administrator.";
            _logger.Warn("GAMING", warn);
            results.Add($"[WARN] {warn}");
        }

        // 1. Game Mode ON
        await _vault.BackupAndSetRegistryAsync(
            @"HKCU\Software\Microsoft\GameBar", "AutoGameModeEnabled", RegistryValueKind.DWord, 1,
            dryRun, "GAMING", snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, ct).ConfigureAwait(false);
        results.Add(dryRun ? "[DRY-RUN] Enable Windows Game Mode" : "[OK] Enabled Windows Game Mode");

        // 2. GameDVR OFF
        await _vault.BackupAndSetRegistryAsync(
            @"HKCU\System\GameConfigStore", "GameDVR_Enabled", RegistryValueKind.DWord, 0,
            dryRun, "GAMING", snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, ct).ConfigureAwait(false);
        await _vault.BackupAndSetRegistryAsync(
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", RegistryValueKind.DWord, 0,
            dryRun, "GAMING", snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, ct).ConfigureAwait(false);
        await _vault.BackupAndSetRegistryAsync(
            @"HKLM\SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", RegistryValueKind.DWord, 0,
            dryRun, "GAMING", snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, ct).ConfigureAwait(false);
        results.Add(dryRun ? "[DRY-RUN] Disable background GameDVR capture overhead" : "[OK] Disabled background GameDVR capture");

        // 3. HAGS (optional, requires reboot)
        if (includeHags)
        {
            await _vault.BackupAndSetRegistryAsync(
                @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", RegistryValueKind.DWord, 2,
                dryRun, "GAMING", snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, ct).ConfigureAwait(false);
            results.Add(dryRun ? "[DRY-RUN] Enable HAGS (HwSchMode=2, reboot required)" : "[OK] Enabled HAGS (restart Windows to activate)");
        }

        // 4. Optimizations for Windowed Games + VRR
        if (includeWindowedAndVrr)
        {
            var cur = ReadString(Registry.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings") ?? "";
            var updated = MergeDirectXSetting(cur, "SwapEffectUpgradeEnable", "1");
            updated = MergeDirectXSetting(updated, "VRROptimizeEnable", "1");
            await _vault.BackupAndSetRegistryAsync(
                @"HKCU\Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", RegistryValueKind.String, updated,
                dryRun, "GAMING", snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, ct).ConfigureAwait(false);
            results.Add(dryRun ? "[DRY-RUN] Enable Windowed Game Optimizations & VRR" : "[OK] Enabled Windowed Game Optimizations & VRR");
        }

        // 5. Power plan (desktop AC only)
        if (includeDesktopPowerPlan && !snapshot.IsLaptop)
        {
            if (dryRun)
            {
                _logger.DryRun("GAMING", "Would activate Ultimate/High Performance power plan on Desktop AC.");
                results.Add("[DRY-RUN] Activate Desktop Ultimate/High Performance power plan");
            }
            else
            {
                await _vault.EnsureRunBackupAsync(snapshot.ActivePowerPlanGuid, snapshot.ActivePowerPlanName, "Gaming Ready Profile", ct).ConfigureAwait(false);
                var pRes = await OptimizerEngine.ActivateDesktopPerformancePlanAsync(ct).ConfigureAwait(false);
                _logger.Log(pRes.Succeeded ? LogLevel.Ok : LogLevel.Info, "GAMING", pRes.Message);
                results.Add(pRes.Message);
            }
        }
        else if (snapshot.IsLaptop)
        {
            results.Add("[SAFE] Laptop detected — preserved battery-safe power plan.");
        }

        // 6. Stale >30d Shader Cache prune (never wipes active shaders!)
        if (pruneStaleShaders)
        {
            var gRes = await _cleanup.RunModuleAsync("G", snapshot, new RunOptions(DryRun: dryRun, CancellationToken: ct)).ConfigureAwait(false);
            results.Add($"[SHADER] {gRes.Summary}");
        }

        return results;
    }

    public List<ShaderCacheInfo> InspectShaderCaches()
    {
        var list = new List<ShaderCacheInfo>();
        foreach (var (label, dir, _, _) in CleanupEngine.DiscoverShaderCacheSpecs(720))
        {
            if (!Directory.Exists(dir)) continue;
            var vendorLabel = label.Replace(" (30+ days)", "");
            var all = _cleanup.ScanDirectory("SHADER", $"{vendorLabel} (Total)", dir, 0, "*", dryRun: true);
            var stale = _cleanup.ScanDirectory("SHADER", $"{vendorLabel} (30+ days)", dir, 720, "*", dryRun: true);
            list.Add(new ShaderCacheInfo(
                vendorLabel,
                dir,
                all.Megabytes,
                stale.Megabytes,
                stale.FileCount));
        }
        return list;
    }

    public static List<BackgroundProcessHog> DetectBackgroundHogs()
    {
        var list = new List<BackgroundProcessHog>();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    var mb = Math.Round(p.WorkingSet64 / (1024d * 1024d), 1);
                    if (mb < 150) continue;
                    double cpu = 0;
                    try { cpu = Math.Round(p.TotalProcessorTime.TotalSeconds, 1); } catch { }
                    var isProt = ProtectedProcesses.Contains(p.ProcessName);
                    var advice = isProt
                        ? "Protected OS / Security / Anti-Cheat process — keep running."
                        : mb > 800
                            ? "High RAM footprint — consider closing while gaming."
                            : "Review if needed during competitive gaming.";
                    list.Add(new BackgroundProcessHog(p.Id, p.ProcessName, mb, cpu, isProt, advice));
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        return list.OrderByDescending(h => h.MemoryMb).Take(15).ToList();
    }

    public static List<DisplayModeCheck> DetectDisplays()
    {
        var list = new List<DisplayModeCheck>();
        try
        {
            var devIdx = 0u;
            var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
            while (EnumDisplayDevices(null, devIdx++, ref dd, 0))
            {
                if ((dd.StateFlags & 1) == 0) continue; // DISPLAY_DEVICE_ATTACHED_TO_DESKTOP
                var curMode = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
                if (!EnumDisplaySettings(dd.DeviceName, -1, ref curMode)) continue;

                var maxHz = curMode.dmDisplayFrequency;
                var mIdx = 0;
                var probe = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
                while (EnumDisplaySettings(dd.DeviceName, mIdx++, ref probe))
                {
                    if (probe.dmPelsWidth == curMode.dmPelsWidth && probe.dmPelsHeight == curMode.dmPelsHeight)
                    {
                        if (probe.dmDisplayFrequency > maxHz && probe.dmDisplayFrequency < 1000)
                            maxHz = probe.dmDisplayFrequency;
                    }
                }

                var monName = dd.DeviceString;
                var mon = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (EnumDisplayDevices(dd.DeviceName, 0, ref mon, 0) && !string.IsNullOrWhiteSpace(mon.DeviceString))
                    monName = mon.DeviceString;

                list.Add(new DisplayModeCheck(
                    dd.DeviceName,
                    monName,
                    curMode.dmPelsWidth,
                    curMode.dmPelsHeight,
                    curMode.dmDisplayFrequency,
                    maxHz,
                    curMode.dmDisplayFrequency >= maxHz - 1));
            }
        }
        catch { }
        return list;
    }

    private static async Task<IReadOnlyList<GamingRuntimeItem>> CheckGamingRuntimesAsync(CancellationToken ct)
    {
        var vcX64 = CheckRegistryDisplayMatch("Visual C++", "x64");
        var vcX86 = CheckRegistryDisplayMatch("Visual C++", "x86");
        var dxInstalled = File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "d3dx9_43.dll"));
        var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam") is not null;
        var epic = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher"));

        // Verify .NET Desktop Runtime presence quickly
        var dotNetRes = await ProcessRunner.RunAsync("dotnet", ["--list-runtimes"], 5_000, ct: ct).ConfigureAwait(false);
        var hasDesktopNet = dotNetRes.ExitCode == 0 && dotNetRes.StdOut.Contains("Microsoft.WindowsDesktop.App", StringComparison.OrdinalIgnoreCase);

        return
        [
            new("VC++ 2015–2022 Redistributable (x64)", "Runtime", "Microsoft.VCRedist.2015+.x64",
                vcX64.Found, vcX64.Version, "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"),
            new("VC++ 2015–2022 Redistributable (x86)", "Runtime", "Microsoft.VCRedist.2015+.x86",
                vcX86.Found, vcX86.Version, "https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist"),
            new("DirectX End-User Runtime (Legacy D3D9)", "Graphics", "Microsoft.DirectX",
                dxInstalled, dxInstalled ? "d3dx9_43.dll present" : "Missing", "https://www.microsoft.com/en-us/download/details.aspx?id=35"),
            new(".NET Windows Desktop Runtime", "Runtime", "Microsoft.DotNet.DesktopRuntime.10",
                hasDesktopNet, hasDesktopNet ? "Installed" : "Missing", "https://dotnet.microsoft.com/download/dotnet"),
            new("Steam Client", "Launcher", "Valve.Steam",
                steam, steam ? "Detected" : "Not Installed", "https://store.steampowered.com/about/"),
            new("Epic Games Launcher", "Launcher", "EpicGames.EpicGamesLauncher",
                epic, epic ? "Detected" : "Not Installed", "https://store.epicgames.com/download")
        ];
    }

    private static (bool Found, string Version) CheckRegistryDisplayMatch(string contains1, string contains2)
    {
        var paths = new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall")
        };
        foreach (var (root, path) in paths)
        {
            try
            {
                using var baseKey = root.OpenSubKey(path);
                if (baseKey is null) continue;
                foreach (var name in baseKey.GetSubKeyNames())
                {
                    using var sub = baseKey.OpenSubKey(name);
                    var disp = sub?.GetValue("DisplayName")?.ToString() ?? "";
                    if (disp.Contains(contains1, StringComparison.OrdinalIgnoreCase) &&
                        disp.Contains(contains2, StringComparison.OrdinalIgnoreCase))
                    {
                        var ver = sub?.GetValue("DisplayVersion")?.ToString() ?? "Installed";
                        return (true, ver);
                    }
                }
            }
            catch { }
        }
        return (false, "Not Found");
    }

    private static async Task<bool> CheckTpm2Async(CancellationToken ct)
    {
        var r = await ProcessRunner.RunPowerShellAsync(
            "try { $t = Get-Tpm -EA Stop; if ($t.TpmPresent -and $t.TpmReady) { '1' } else { '0' } } " +
            "catch { $c = Get-CimInstance -Namespace root\\cimv2\\security\\microsofttpm -ClassName Win32_Tpm -EA SilentlyContinue; if ($c -and $c.SpecVersion -match '^2') { '1' } else { '0' } }",
            10_000, ct: ct).ConfigureAwait(false);
        return r.StdOut.Trim().EndsWith("1", StringComparison.Ordinal);
    }

    private static async Task<bool> CheckSecureBootAsync(CancellationToken ct)
    {
        var r = await ProcessRunner.RunPowerShellAsync(
            "try { if (Confirm-SecureBootUEFI -EA Stop) { '1' } else { '0' } } catch { '0' }",
            10_000, ct: ct).ConfigureAwait(false);
        if (r.StdOut.Trim().EndsWith("1", StringComparison.Ordinal)) return true;
        return (ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") ?? 0) == 1;
    }

    private static Task<bool> CheckUefiAsync(CancellationToken ct)
    {
        var fw = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled");
        if (fw is not null) return Task.FromResult(true);
        var env = Environment.GetEnvironmentVariable("firmware_type");
        return Task.FromResult(string.Equals(env, "UEFI", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<bool> CheckVbsHvciAsync(CancellationToken ct)
    {
        var hvciReg = ReadDword(Registry.LocalMachine,
            @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
        if (hvciReg == 1) return true;
        var r = await ProcessRunner.RunPowerShellAsync(
            "try { $dg = Get-CimInstance -ClassName Win32_DeviceGuard -Namespace root\\Microsoft\\Windows\\DeviceGuard -EA Stop; " +
            "if ($dg.SecurityServicesRunning -contains 2) { '1' } else { '0' } } catch { '0' }",
            10_000, ct: ct).ConfigureAwait(false);
        return r.StdOut.Trim().EndsWith("1", StringComparison.Ordinal);
    }

    public static string MergeDirectXSetting(string existing, string key, string value)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in existing.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var idx = part.IndexOf('=');
            if (idx > 0)
                dict[part[..idx].Trim()] = part[(idx + 1)..].Trim();
        }
        dict[key] = value;
        return string.Join(";", dict.Select(kv => $"{kv.Key}={kv.Value}")) + ";";
    }

    private static int? ReadDword(RegistryKey root, string path, string name)
    {
        try
        {
            using var k = root.OpenSubKey(path);
            var v = k?.GetValue(name);
            return v is int i ? i : null;
        }
        catch { return null; }
    }

    private static string? ReadString(RegistryKey root, string path, string name)
    {
        try
        {
            using var k = root.OpenSubKey(path);
            return k?.GetValue(name)?.ToString();
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
        public int dmICMMethod;
        public int dmICMIntent;
        public int dmMediaType;
        public int dmDitherType;
        public int dmReserved1;
        public int dmReserved2;
        public int dmPanningWidth;
        public int dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    private static extern bool EnumDisplayDevices(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
}
