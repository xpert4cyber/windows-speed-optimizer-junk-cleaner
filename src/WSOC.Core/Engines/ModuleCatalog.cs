using Wsoc.Core.Models;

namespace Wsoc.Core.Engines;

public static class ModuleCatalog
{
    public static readonly IReadOnlyList<WsocModuleDescriptor> AllModules =
    [
        // Junk Cleaner Modules (CLN-01 .. CLN-13, internally mapped to A-M)
        new("CLN-01", "Active Temp Files (ACL-Safe)", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, true, true,
            "Cleans unlocked files 1h+ old inside Windows\\Temp, %TEMP%, and Downloaded Program Files.",
            "Preserves root folder NTFS ACLs, skips reparse points & in-use files.", EstimatedSeconds: 3),
        new("CLN-02", "Browser Disposable Caches", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, false, true,
            "Clears Cache, Code Cache, GPUCache, Dawn caches & cache2 across Edge, Chrome, Brave, Vivaldi, Opera/GX, and Firefox.",
            "Never touches Cookies, Passwords, Login Data, History, or Bookmarks.", EstimatedSeconds: 4),
        new("CLN-03", "Crash Dumps & WER Reports", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, true, true,
            "Clears Minidump, MEMORY.DMP, LiveKernelReports\\*.dmp, CrashDumps, and Windows Error Reporting queues.",
            "Safe to remove unless actively debugging a recent BSOD.", EstimatedSeconds: 2),
        new("CLN-04", "Delivery Optimization & WU Cache", ModuleCategory.Cleaner, RiskLevel.LowRisk, false, true, true,
            "Stops wuauserv/bits cleanly, clears SoftwareDistribution\\Download, restores services & runs Delivery Optimization purge.",
            "Pending-reboot guard keeps staged updates intact; preserves DataStore history.", EstimatedSeconds: 12),
        new("CLN-05", "Explorer & INetCache Cleanup", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, false, true,
            "Cleans INetCache, stale Windows\\Caches\\*.db, Explorer\\*.tmp, and refreshes Shell icon associations.",
            "Skips container.dat and preserves Quick Access pins (AutomaticDestinations).", EstimatedSeconds: 3),
        new("CLN-06", "Font Cache & Store LocalCache", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, true, true,
            "Cycles FontCache safely to remove *.dat cache files and clears Microsoft Store LocalCache.",
            "No disruptive wsreset.exe GUI launch; restores FontCache service state.", EstimatedSeconds: 8),
        new("CLN-07", "GPU & DirectX Stale Shaders", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, false, true,
            "Prunes only shader files older than 30 days (720h) in DirectX, NVIDIA, AMD, and Intel shader caches.",
            "Preserves active game shaders to prevent recompilation stutter.", EstimatedSeconds: 2),
        new("CLN-08", "Hibernation (hiberfil.sys) Audit", ModuleCategory.Cleaner, RiskLevel.HardwareAware, true, true, true,
            "Reports hiberfil.sys size and Fast Startup state; optional disable/reduced mode on Desktops only.",
            "Laptop/Battery profiles are always protected automatically.", EstimatedSeconds: 2),
        new("CLN-09", "Windows Search Indexing Health", ModuleCategory.Diagnostics, RiskLevel.ZeroRisk, false, false, true,
            "Cleans Search LocalCache, inspects WSearch service status, and flags bloated (>4 GB) Windows.db/edb.",
            "Never deletes or corrupts the live Search index database.", EstimatedSeconds: 2),
        new("CLN-10", "Oversized Event Logs Selective Trim", ModuleCategory.Cleaner, RiskLevel.LowRisk, false, true, true,
            "Clears only oversized (>20 MB) non-critical Windows Event Logs via wevtutil.exe.",
            "Always preserves Security, System, Application, Setup, Defender, PowerShell & Sysmon logs.", EstimatedSeconds: 5),
        new("CLN-11", "Safe Disk Cleanup (Profile 100)", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, true, true,
            "Configures VolumeCaches StateFlags0100 with a 180s watchdog and runs cleanmgr.exe /sagerun:100.",
            "Explicitly locks DownloadsFolder=0 and D3D Shader Cache=0.", EstimatedSeconds: 35),
        new("CLN-12", "Local App & Developer Caches", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, false, true,
            "Cleans disposable caches for VS Code, Discord, Teams, Steam htmlcache, and optional pip/npm/NuGet caches.",
            "Dev package caches are opt-in only (toggle above).", EstimatedSeconds: 4),
        new("CLN-13", "WinSxS Component Store Cleanup", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, true, true,
            "Runs DISM /StartComponentCleanup (or /AnalyzeComponentStore in Dry-Run) to remove superseded components.",
            "Never touches WinSxS files directly; 100% Microsoft-supported servicing.", EstimatedSeconds: 45),

        // Performance Engine Modules (OPT-01 .. OPT-13, internally mapped to N-Z)
        new("OPT-01", "Network Stack & DNS Tuning", ModuleCategory.Optimizer, RiskLevel.ZeroRisk, false, true, true,
            "Flushes DNS/ARP/NetBIOS caches and verifies TCP autotuninglevel=normal and RSS=enabled.",
            "Avoids the bandwidth-throttling 'autotuninglevel=disabled' myth.", EstimatedSeconds: 5),
        new("OPT-02", "Storage TRIM & Drive Optimization", ModuleCategory.Optimizer, RiskLevel.ZeroRisk, false, true, true,
            "Verifies NTFS/ReFS TRIM (DisableDeleteNotify=0) and runs defrag.exe /C /O /H across all fixed volumes.",
            "Auto-selects TRIM/Retrim on SSD/NVMe and Defrag only on HDD.", EstimatedSeconds: 25),
        new("OPT-03", "Power Plan (Hardware-Aware)", ModuleCategory.Optimizer, RiskLevel.HardwareAware, true, true, true,
            "Activates Ultimate Performance (or High Performance fallback) on AC Desktops; backs up active GUID.",
            "Protects Laptop battery life and Modern Standby firmware policies.", EstimatedSeconds: 2),
        new("OPT-04", "NTFS Filesystem Tuning (fsutil)", ModuleCategory.Optimizer, RiskLevel.LowRisk, true, true, true,
            "Sets memoryusage=2 (if RAM >=4 GB), disablelastaccess=1, and disable8dot3=1; saves exact prior values.",
            "Full exact rollback supported via Backup Vault.", EstimatedSeconds: 3),
        new("OPT-05", "Recycle Bin (All Drives)", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, false, true,
            "Empties Recycle Bin via the official Windows Shell API across every ready fixed volume.",
            "Never deletes C:\\$Recycle.Bin SID folders directly.", EstimatedSeconds: 3),
        new("OPT-06", "Startup Delay & Service Hygiene", ModuleCategory.Optimizer, RiskLevel.ZeroRisk, true, true, true,
            "Audits Run entries, sets StartupDelayInMSec=0, and disables unused RetailDemo service if present.",
            "Never disables Defender, Update, Firewall, or core OS services.", EstimatedSeconds: 3),
        new("OPT-07", "Timer Hygiene & Shutdown Timeouts", ModuleCategory.Optimizer, RiskLevel.LowRisk, true, true, true,
            "Removes forced legacy HPET (useplatformclock=Yes) if found; sets crisp MenuShowDelay & shutdown timeouts.",
            "Keeps native invariant TSC hardware timer active.", EstimatedSeconds: 3),
        new("OPT-08", "Promoted Bloatware Prevention", ModuleCategory.Optimizer, RiskLevel.ZeroRisk, true, true, true,
            "Disables silent Store ad-app installs and Consumer Features via ContentDeliveryManager & CloudContent.",
            "Never forcibly uninstalls existing user apps.", EstimatedSeconds: 2),
        new("OPT-09", "Visual Effects (Balanced Snappy)", ModuleCategory.Optimizer, RiskLevel.ZeroRisk, true, false, true,
            "Reduces sluggish window/taskbar animations while keeping ClearType fonts & thumbnails crisp.",
            "Full per-value registry backup enables 1-click undo.", EstimatedSeconds: 2),
        new("OPT-10", "OS Integrity Check (DISM)", ModuleCategory.Diagnostics, RiskLevel.ZeroRisk, false, true, true,
            "Verifies Component Store integrity via DISM /CheckHealth and recommends Deep Repair if needed.",
            "Read-only health check; deep repair lives in Repair & Vault tab.", EstimatedSeconds: 10),
        new("OPT-11", "Game Mode & GameDVR Capture Off", ModuleCategory.Gaming, RiskLevel.ZeroRisk, true, true, true,
            "Enables Windows Game Mode, disables background GameDVR video capture, and checks HAGS status.",
            "All 4 registry keys snapshotted in Backup Vault for instant rollback.", EstimatedSeconds: 2),
        new("OPT-12", "Storage Health & <15% SSD Alert", ModuleCategory.Diagnostics, RiskLevel.ZeroRisk, false, false, true,
            "Audits fixed drive free-space slack (<15% SSD slowdown alert) and queries PhysicalDisk SMART health.",
            "100% read-only telemetry inspection.", EstimatedSeconds: 3),
        new("OPT-13", "Stale Prefetch (>30d) & Reboot Check", ModuleCategory.Cleaner, RiskLevel.ZeroRisk, false, true, true,
            "Prunes only stale .pf files older than 30 days and re-checks pending reboot flags.",
            "Keeps layout.ini, ReadyBoot, and active Prefetch intact.", EstimatedSeconds: 2)
    ];

    private static readonly Dictionary<string, string> CodeToEngine = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CLN-01"] = "A", ["CLN-02"] = "B", ["CLN-03"] = "C", ["CLN-04"] = "D",
        ["CLN-05"] = "E", ["CLN-06"] = "F", ["CLN-07"] = "G", ["CLN-08"] = "H",
        ["CLN-09"] = "I", ["CLN-10"] = "J", ["CLN-11"] = "K", ["CLN-12"] = "L", ["CLN-13"] = "M",
        ["OPT-01"] = "N", ["OPT-02"] = "O", ["OPT-03"] = "P", ["OPT-04"] = "Q",
        ["OPT-05"] = "R", ["OPT-06"] = "S", ["OPT-07"] = "T", ["OPT-08"] = "U",
        ["OPT-09"] = "V", ["OPT-10"] = "W", ["OPT-11"] = "X", ["OPT-12"] = "Y", ["OPT-13"] = "Z"
    };

    private static readonly Dictionary<string, string> EngineToCode =
        CodeToEngine.ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.OrdinalIgnoreCase);

    public static string ToEngineKey(string id)
    {
        var t = (id ?? "").Trim().ToUpperInvariant();
        return CodeToEngine.TryGetValue(t, out var k) ? k : t;
    }

    public static string ToDisplayCode(string engineKeyOrCode)
    {
        var t = (engineKeyOrCode ?? "").Trim().ToUpperInvariant();
        return EngineToCode.TryGetValue(t, out var c) ? c : t;
    }

    public static bool IsCleanerKey(string engineKey) => "ABCDEFGHIJKLMZR".Contains(engineKey, StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<WsocModuleDescriptor> CleanerModules =>
        AllModules.Where(m => m.Id.StartsWith("CLN-", StringComparison.Ordinal)).ToList();

    public static IReadOnlyList<WsocModuleDescriptor> OptimizerModules =>
        AllModules.Where(m => m.Id.StartsWith("OPT-", StringComparison.Ordinal)).ToList();

    public static int EstimateSeconds(IEnumerable<string> moduleIds, bool dryRun = false)
    {
        var keys = moduleIds.Select(ToDisplayCode).Distinct(StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var total = AllModules.Where(m => keys.Contains(m.Id)).Sum(m => dryRun ? Math.Max(1, m.EstimatedSeconds / 2) : m.EstimatedSeconds);
        return Math.Max(2, total);
    }
}
