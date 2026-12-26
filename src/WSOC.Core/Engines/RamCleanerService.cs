using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Enterprise-grade, 100% native Win32/NT kernel RAM Cleaner &amp; Memory Optimizer.
/// Uses genuine Windows Memory Manager APIs (identical to Sysinternals RAMMap):
/// - GlobalMemoryStatusEx &amp; GetPerformanceInfo for real-time physical/cache/commit/pool metrics
/// - EmptyWorkingSet for ACL-safe, foreground-aware per-process working set trimming
/// - NtSetSystemInformation(SystemMemoryListInformation = 80) for Low-Priority Standby,
///   Modified Page List flush, Full Standby purge, and optional System-wide EmptyWorkingSets
/// - NtSetSystemInformation(SystemCombinePhysicalMemoryInformation = 130) for zero-stutter page combining
/// - Zero snake-oil memory-allocation tricks, zero silent process killing, zero third-party deps.
/// </summary>
public sealed class RamCleanerService
{
    private readonly WsocLogger _logger;

    private const int SystemMemoryListInformation = 80;
    private const int SystemCombinePhysicalMemoryInformation = 130;

    private const int MemoryEmptyWorkingSets = 2;
    private const int MemoryFlushModifiedList = 3;
    private const int MemoryPurgeStandbyList = 4;
    private const int MemoryPurgeLowPriorityStandbyList = 5;

    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint ProcessSetQuota = 0x0100;
    private const uint TokenAdjustPrivileges = 0x0020;
    private const uint TokenQuery = 0x0008;
    private const uint SePrivilegeEnabled = 0x00000002;
    private const int ErrorNotAllAssigned = 1300;

    private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "MemCompression", "Secure System",
        "smss", "csrss", "wininit", "services", "lsass", "lsaiso", "winlogon",
        "dwm", "fontdrvhost", "WUDFHost", "audiodg", "spoolsv",
        "MsMpEng", "NisSrv", "SecurityHealthService", "SecurityHealthSystray", "SgrmBroker", "WdNisSvc",
        "vgk", "vgc", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService",
        "WSOC"
    };

    public static IReadOnlyList<RamStrategyDescriptor> Strategies { get; } =
    [
        new("RAM-01", "Trim Idle Process Working Sets", RiskLevel.ZeroRisk, RequiresAdmin: false, DefaultSelected: true, EstimatedSeconds: 3,
            "Calls Win32 EmptyWorkingSet on accessible non-protected processes so unused cold pages are released immediately.",
            "Protects System, Defender/SOC, DWM, audio, anti-cheat, WSOC, and optionally the active foreground app/game."),
        new("RAM-02", "Purge Low-Priority Standby List", RiskLevel.ZeroRisk, RequiresAdmin: true, DefaultSelected: true, EstimatedSeconds: 1,
            "Invokes NtSetSystemInformation (MemoryPurgeLowPriorityStandbyList) to free low-priority cached pages with zero stutter.",
            "Keeps hot/frequently used OS & game caches warm. Best everyday safe strategy."),
        new("RAM-03", "Combine Identical Physical Pages", RiskLevel.ZeroRisk, RequiresAdmin: true, DefaultSelected: true, EstimatedSeconds: 2,
            "Uses native Windows page combining (class 130) to deduplicate identical read-only physical RAM pages across processes.",
            "Zero disk writes, zero stutter, Windows 10/11 native kernel feature."),
        new("RAM-04", "Flush Modified Page List", RiskLevel.LowRisk, RequiresAdmin: true, DefaultSelected: true, EstimatedSeconds: 2,
            "Flushes dirty modified pages cleanly to storage/pagefile so Windows can recycle them immediately.",
            "Zero data loss; requires Administrator (SeProfileSingleProcessPrivilege)."),
        new("RAM-05", "Compact WSOC Memory & Managed Heap", RiskLevel.ZeroRisk, RequiresAdmin: false, DefaultSelected: true, EstimatedSeconds: 1,
            "Runs a Gen2 + Large Object Heap compaction and trims WSOC's own working set after large system/drive scans.",
            "Clears WSOC's temporary scan buffers cleanly."),
        new("RAM-06", "Purge Full Standby File Cache (Pre-Game / AI)", RiskLevel.LowRisk, RequiresAdmin: true, DefaultSelected: false, EstimatedSeconds: 2,
            "Empties the entire Standby cache list (identical to Sysinternals RAMMap → Empty Standby List).",
            "Windows gradually refills Standby cache during normal use. Best right before heavy games, VMs, or local LLMs."),
        new("RAM-07", "System-Wide Empty Working Sets (RAMMap-Style)", RiskLevel.Elevated, RequiresAdmin: true, DefaultSelected: false, EstimatedSeconds: 2,
            "Triggers kernel MemoryEmptyWorkingSets across all sessions for maximum immediate free RAM.",
            "Opt-in only: active apps may briefly fault pages back in (~0.5–1s). Do not run in a tight loop.")
    ];

    public RamCleanerService(WsocLogger logger)
    {
        _logger = logger;
    }

    public static bool IsProtectedProcessName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && ProtectedProcessNames.Contains(name);

    public RamMemorySnapshot CaptureSnapshot()
    {
        var mem = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        var hasMem = GlobalMemoryStatusEx(ref mem);

        var perf = new PerformanceInformation { Cb = (uint)Marshal.SizeOf<PerformanceInformation>() };
        var hasPerf = GetPerformanceInfo(out perf, (int)perf.Cb);

        double pageSize = hasPerf && perf.PageSize.ToInt64() > 0 ? perf.PageSize.ToInt64() : 4096.0;
        const double mb = 1024d * 1024d;

        double totalPhys = hasMem ? mem.TotalPhys / mb : (hasPerf ? perf.PhysicalTotal.ToInt64() * pageSize / mb : 0);
        double availPhys = hasMem ? mem.AvailPhys / mb : (hasPerf ? perf.PhysicalAvailable.ToInt64() * pageSize / mb : 0);
        double usedPhys = Math.Max(0, totalPhys - availPhys);
        double usedPct = totalPhys > 0 ? Math.Clamp((usedPhys / totalPhys) * 100.0, 0, 100) : 0;

        double sysCache = hasPerf ? perf.SystemCache.ToInt64() * pageSize / mb : 0;
        double commitTotal = hasPerf ? perf.CommitTotal.ToInt64() * pageSize / mb : 0;
        double commitLimit = hasPerf ? perf.CommitLimit.ToInt64() * pageSize / mb : 0;
        double commitPeak = hasPerf ? perf.CommitPeak.ToInt64() * pageSize / mb : 0;
        double kernTotal = hasPerf ? perf.KernelTotal.ToInt64() * pageSize / mb : 0;
        double kernPaged = hasPerf ? perf.KernelPaged.ToInt64() * pageSize / mb : 0;
        double kernNonPaged = hasPerf ? perf.KernelNonpaged.ToInt64() * pageSize / mb : 0;

        return new RamMemorySnapshot(
            TotalPhysMb: Math.Round(totalPhys, 1),
            UsedPhysMb: Math.Round(usedPhys, 1),
            AvailablePhysMb: Math.Round(availPhys, 1),
            UsedPercent: Math.Round(usedPct, 1),
            SystemCacheMb: Math.Round(sysCache, 1),
            CommitTotalMb: Math.Round(commitTotal, 1),
            CommitLimitMb: Math.Round(commitLimit, 1),
            CommitPeakMb: Math.Round(commitPeak, 1),
            KernelTotalMb: Math.Round(kernTotal, 1),
            KernelPagedMb: Math.Round(kernPaged, 1),
            KernelNonPagedMb: Math.Round(kernNonPaged, 1),
            PageSizeBytes: (long)pageSize,
            ProcessCount: hasPerf ? (int)perf.ProcessCount : 0,
            ThreadCount: hasPerf ? (int)perf.ThreadCount : 0,
            HandleCount: hasPerf ? (int)perf.HandleCount : 0,
            CapturedAt: DateTime.Now);
    }

    public IReadOnlyList<RamProcessEntry> ListTopProcesses(int maxCount = 60, bool skipForeground = true)
    {
        var fgPid = GetForegroundProcessId();
        var myPid = Environment.ProcessId;
        var list = new List<RamProcessEntry>();

        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var name = p.ProcessName;
                var pid = p.Id;
                var wsMb = Math.Round(p.WorkingSet64 / (1024d * 1024d), 1);
                double privMb;
                try { privMb = Math.Round(p.PrivateMemorySize64 / (1024d * 1024d), 1); }
                catch { privMb = 0; }

                var isFg = pid == fgPid;
                var protReason = "";
                if (pid <= 4) protReason = "OS Kernel";
                else if (pid == myPid) protReason = "WSOC Process";
                else if (IsProtectedProcessName(name)) protReason = "Critical OS / SOC / Anti-Cheat";
                else if (skipForeground && isFg) protReason = "Active Foreground App";

                list.Add(new RamProcessEntry(
                    pid, name, wsMb, privMb,
                    IsProtected: !string.IsNullOrEmpty(protReason),
                    IsForeground: isFg,
                    ProtectionReason: string.IsNullOrEmpty(protReason) ? "Trimmable" : protReason));
            }
            catch { }
            finally { p.Dispose(); }
        }

        return list
            .OrderByDescending(x => x.WorkingSetMb)
            .Take(Math.Max(1, maxCount))
            .ToList();
    }

    public Task<RamCleanResult> OptimizeAsync(
        IEnumerable<string> strategyIds,
        bool dryRun,
        bool skipForeground = true,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
        => Task.Run(() => OptimizeCore(strategyIds, dryRun, skipForeground, progress, ct), ct);

    public (int Trimmed, int Skipped, double FreedMb) TrimSelectedProcesses(
        IEnumerable<int> pids,
        bool dryRun,
        bool skipForeground = true)
    {
        var fgPid = skipForeground ? GetForegroundProcessId() : 0;
        var myPid = Environment.ProcessId;
        int trimmed = 0, skipped = 0;
        long freedBytes = 0;

        foreach (var pid in pids.Distinct())
        {
            if (pid <= 4 || pid == myPid || (skipForeground && pid == fgPid))
            {
                skipped++;
                continue;
            }
            try
            {
                using var proc = Process.GetProcessById(pid);
                if (IsProtectedProcessName(proc.ProcessName))
                {
                    skipped++;
                    continue;
                }
                var before = proc.WorkingSet64;
                if (dryRun)
                {
                    freedBytes += (long)(before * 0.25); // conservative dry-run estimate
                    trimmed++;
                    continue;
                }
                if (!TryEmptyProcessWorkingSet(pid))
                {
                    skipped++;
                    continue;
                }
                proc.Refresh();
                var after = proc.WorkingSet64;
                if (before > after) freedBytes += before - after;
                trimmed++;
            }
            catch
            {
                skipped++;
            }
        }

        var mb = Math.Round(freedBytes / (1024d * 1024d), 2);
        _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, "RAM",
            $"{(dryRun ? "Would trim" : "Trimmed")} {trimmed} selected process(es) (~{mb:N1} MB {(dryRun ? "est." : "working set released")}, {skipped} protected/inaccessible skipped).");
        return (trimmed, skipped, mb);
    }

    public static int EstimateSeconds(IEnumerable<string> strategyIds, bool dryRun)
    {
        if (dryRun) return 2;
        var set = strategyIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sum = Strategies.Where(s => set.Contains(s.Id)).Sum(s => s.EstimatedSeconds);
        return Math.Max(2, sum);
    }

    private RamCleanResult OptimizeCore(
        IEnumerable<string> strategyIds,
        bool dryRun,
        bool skipForeground,
        IProgress<TaskProgressReport>? progress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var ids = strategyIds
            .Select(x => x.Trim().ToUpperInvariant())
            .Where(x => Strategies.Any(s => s.Id == x))
            .Distinct()
            .ToList();

        _logger.Section("RAM", $"Starting RAM Cleaner ({(dryRun ? "DRY-RUN PREVIEW" : "LIVE APPLY")}) — {ids.Count} strategy(s)");

        var before = CaptureSnapshot();
        var hasProfilePriv = !dryRun && TryEnablePrivilege("SeProfileSingleProcessPrivilege");
        var hasQuotaPriv = !dryRun && TryEnablePrivilege("SeIncreaseQuotaPrivilege");
        var canKernelMem = hasProfilePriv;

        var results = new List<RamStrategyResult>();
        int trimmedProcs = 0, skippedProcs = 0;

        for (var i = 0; i < ids.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var id = ids[i];
            var desc = Strategies.First(s => s.Id == id);
            var pct = Math.Clamp((int)Math.Round(((i + 0.15) / Math.Max(1, ids.Count)) * 90) + 5, 5, 95);
            progress?.Report(new TaskProgressReport(pct, $"[{id}] {desc.Name}..."));

            switch (id)
            {
                case "RAM-01":
                {
                    var (t, s, estMb) = RunTrimIdleWorkingSets(dryRun, skipForeground, ct);
                    trimmedProcs += t;
                    skippedProcs += s;
                    results.Add(new RamStrategyResult(id, desc.Name, true, false, dryRun,
                        dryRun
                            ? $"Would trim {t} eligible non-protected process(es) (~{estMb:N0} MB est. reclaimable, {s} protected/skipped)."
                            : $"Trimmed {t} idle working set(s) ({estMb:N1} MB working set delta, {s} protected/inaccessible skipped).",
                        estMb));
                    _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, id, results[^1].Summary);
                    break;
                }
                case "RAM-02":
                    results.Add(RunMemoryListCommand(id, desc.Name, MemoryPurgeLowPriorityStandbyList, dryRun, canKernelMem, before.SystemCacheMb * 0.35));
                    break;
                case "RAM-03":
                    results.Add(RunCombinePhysicalMemory(id, desc.Name, dryRun, canKernelMem, before.PageSizeBytes));
                    break;
                case "RAM-04":
                    results.Add(RunMemoryListCommand(id, desc.Name, MemoryFlushModifiedList, dryRun, canKernelMem, 0));
                    break;
                case "RAM-05":
                {
                    var r = RunCompactSelf(id, desc.Name, dryRun);
                    results.Add(r);
                    break;
                }
                case "RAM-06":
                    results.Add(RunMemoryListCommand(id, desc.Name, MemoryPurgeStandbyList, dryRun, canKernelMem, before.SystemCacheMb));
                    break;
                case "RAM-07":
                    results.Add(RunMemoryListCommand(id, desc.Name, MemoryEmptyWorkingSets, dryRun, canKernelMem || hasQuotaPriv, before.UsedPhysMb * 0.25));
                    break;
            }
        }

        // Brief settle so OS memory counters reflect reclaimed pages accurately
        if (!dryRun) Thread.Sleep(250);
        var after = dryRun ? before : CaptureSnapshot();
        var freedPhys = Math.Max(0, Math.Round(after.AvailablePhysMb - before.AvailablePhysMb, 1));
        var freedCache = Math.Max(0, Math.Round(before.SystemCacheMb - after.SystemCacheMb, 1));
        var freedPct = before.TotalPhysMb > 0 ? Math.Round((freedPhys / before.TotalPhysMb) * 100.0, 1) : 0;

        sw.Stop();
        progress?.Report(new TaskProgressReport(100,
            dryRun
                ? $"RAM Dry-Run preview complete ({results.Count} strategies analyzed)."
                : $"RAM optimized in {sw.Elapsed.TotalSeconds:N1}s — Freed {freedPhys:N1} MB physical RAM ({after.UsedPercent:N1}% used)."));

        _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, "RAM",
            dryRun
                ? $"Preview complete: Used={before.UsedPhysMb:N0}/{before.TotalPhysMb:N0} MB ({before.UsedPercent:N1}%), Cache={before.SystemCacheMb:N0} MB."
                : $"Before={before.UsedPhysMb:N0} MB ({before.UsedPercent:N1}%) -> After={after.UsedPhysMb:N0} MB ({after.UsedPercent:N1}%) | Freed={freedPhys:N1} MB ({freedPct:N1}%) | CacheDelta={freedCache:N1} MB | Time={sw.Elapsed.TotalSeconds:N1}s");

        return new RamCleanResult(
            Before: before,
            After: after,
            FreedPhysMb: freedPhys,
            FreedCacheMb: freedCache,
            FreedPercentOfTotal: freedPct,
            TrimmedProcesses: trimmedProcs,
            SkippedProcesses: skippedProcs,
            WasDryRun: dryRun,
            HasKernelPrivilege: canKernelMem || hasQuotaPriv,
            StrategyResults: results,
            Duration: sw.Elapsed,
            CompletedAt: DateTime.Now);
    }

    private (int Trimmed, int Skipped, double Mb) RunTrimIdleWorkingSets(bool dryRun, bool skipForeground, CancellationToken ct)
    {
        var fgPid = skipForeground ? GetForegroundProcessId() : 0;
        var myPid = Environment.ProcessId;
        int trimmed = 0, skipped = 0;
        long deltaBytes = 0;

        foreach (var proc in Process.GetProcesses())
        {
            if (ct.IsCancellationRequested) { proc.Dispose(); break; }
            try
            {
                var pid = proc.Id;
                if (pid <= 4 || pid == myPid || (skipForeground && pid == fgPid) || IsProtectedProcessName(proc.ProcessName))
                {
                    skipped++;
                    continue;
                }
                var before = proc.WorkingSet64;
                if (before < 2 * 1024 * 1024) // skip tiny <2 MB idle helpers
                {
                    skipped++;
                    continue;
                }
                if (dryRun)
                {
                    deltaBytes += (long)(before * 0.20);
                    trimmed++;
                    continue;
                }
                if (!TryEmptyProcessWorkingSet(pid))
                {
                    skipped++;
                    continue;
                }
                proc.Refresh();
                var after = proc.WorkingSet64;
                if (before > after) deltaBytes += before - after;
                trimmed++;
            }
            catch
            {
                skipped++;
            }
            finally { proc.Dispose(); }
        }

        return (trimmed, skipped, Math.Round(deltaBytes / (1024d * 1024d), 1));
    }

    private RamStrategyResult RunMemoryListCommand(
        string id, string name, int command, bool dryRun, bool hasPriv, double estMb)
    {
        if (dryRun)
        {
            var r = new RamStrategyResult(id, name, true, false, true,
                estMb > 0
                    ? $"Would invoke NtSetSystemInformation(class=80, cmd={command}) (~{estMb:N0} MB est. eligible)."
                    : $"Would invoke NtSetSystemInformation(class=80, cmd={command}).",
                Math.Round(estMb, 1));
            _logger.DryRun(id, r.Summary);
            return r;
        }
        if (!hasPriv)
        {
            var r = new RamStrategyResult(id, name, false, true, false,
                "Requires Administrator (SeProfileSingleProcessPrivilege) — relaunch as Admin to execute.", 0);
            _logger.Skip(id, r.Summary);
            return r;
        }

        var ptr = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            Marshal.WriteInt32(ptr, command);
            var status = NtSetSystemInformation(SystemMemoryListInformation, ptr, sizeof(int));
            if (status == 0)
            {
                var r = new RamStrategyResult(id, name, true, false, false,
                    $"Kernel memory list command ({command}) succeeded (NTSTATUS 0x00000000).", Math.Round(estMb, 1));
                _logger.Ok(id, r.Summary);
                return r;
            }
            var fail = new RamStrategyResult(id, name, false, false, false,
                $"NtSetSystemInformation returned NTSTATUS 0x{status:X8} (privilege or OS policy blocked).", 0);
            _logger.Warn(id, fail.Summary);
            return fail;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private RamStrategyResult RunCombinePhysicalMemory(string id, string name, bool dryRun, bool hasPriv, long pageSize)
    {
        if (dryRun)
        {
            var r = new RamStrategyResult(id, name, true, false, true,
                "Would invoke Windows native Memory Combine (NtSetSystemInformation class=130).", 0);
            _logger.DryRun(id, r.Summary);
            return r;
        }
        if (!hasPriv)
        {
            var r = new RamStrategyResult(id, name, false, true, false,
                "Requires Administrator (SeProfileSingleProcessPrivilege) — relaunch as Admin to execute.", 0);
            _logger.Skip(id, r.Summary);
            return r;
        }

        var info = new MemoryCombineInformationEx();
        var size = Marshal.SizeOf<MemoryCombineInformationEx>();
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(info, ptr, false);
            var status = NtSetSystemInformation(SystemCombinePhysicalMemoryInformation, ptr, size);
            if (status == 0)
            {
                var outInfo = Marshal.PtrToStructure<MemoryCombineInformationEx>(ptr);
                var freedMb = Math.Round(((double)outInfo.PagesCombined * Math.Max(4096L, pageSize)) / (1024d * 1024d), 1);
                var r = new RamStrategyResult(id, name, true, false, false,
                    $"Combined {outInfo.PagesCombined:N0} duplicate physical page(s) ({freedMb:N1} MB deduplicated).", freedMb);
                _logger.Ok(id, r.Summary);
                return r;
            }
            var fail = new RamStrategyResult(id, name, false, false, false,
                $"Memory Combine returned NTSTATUS 0x{status:X8}.", 0);
            _logger.Warn(id, fail.Summary);
            return fail;
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private RamStrategyResult RunCompactSelf(string id, string name, bool dryRun)
    {
        var beforeSelf = Process.GetCurrentProcess().WorkingSet64;
        if (dryRun)
        {
            var r = new RamStrategyResult(id, name, true, false, true,
                $"Would compact WSOC managed heap & trim own working set (currently {beforeSelf / (1024d * 1024d):N1} MB).",
                Math.Round(beforeSelf / (1024d * 1024d) * 0.35, 1));
            _logger.DryRun(id, r.Summary);
            return r;
        }

        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        try { EmptyWorkingSet(GetCurrentProcess()); } catch { }

        using var self = Process.GetCurrentProcess();
        var afterSelf = self.WorkingSet64;
        var freedMb = Math.Max(0, Math.Round((beforeSelf - afterSelf) / (1024d * 1024d), 1));
        var res = new RamStrategyResult(id, name, true, false, false,
            $"Compacted WSOC heap & working set ({beforeSelf / (1024d * 1024d):N1} MB → {afterSelf / (1024d * 1024d):N1} MB).", freedMb);
        _logger.Ok(id, res.Summary);
        return res;
    }

    private static bool TryEmptyProcessWorkingSet(int pid)
    {
        var handle = OpenProcess(ProcessSetQuota | ProcessQueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return false;
        try
        {
            return EmptyWorkingSet(handle);
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static bool TryEnablePrivilege(string privilegeName)
    {
        if (!OpenProcessToken(GetCurrentProcess(), TokenAdjustPrivileges | TokenQuery, out var token))
            return false;
        try
        {
            if (!LookupPrivilegeValue(null, privilegeName, out var luid))
                return false;
            var tp = new TokenPrivileges
            {
                PrivilegeCount = 1,
                Luid = luid,
                Attributes = SePrivilegeEnabled
            };
            if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero))
                return false;
            return Marshal.GetLastWin32Error() != ErrorNotAllAssigned;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    private static int GetForegroundProcessId()
    {
        try
        {
            var hWnd = GetForegroundWindow();
            if (hWnd == IntPtr.Zero) return 0;
            _ = GetWindowThreadProcessId(hWnd, out var pid);
            return (int)pid;
        }
        catch
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public uint Cb;
        public IntPtr CommitTotal;
        public IntPtr CommitLimit;
        public IntPtr CommitPeak;
        public IntPtr PhysicalTotal;
        public IntPtr PhysicalAvailable;
        public IntPtr SystemCache;
        public IntPtr KernelTotal;
        public IntPtr KernelPaged;
        public IntPtr KernelNonpaged;
        public IntPtr PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCombineInformationEx
    {
        public IntPtr Handle;
        public ulong PagesCombined;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenPrivileges
    {
        public uint PrivilegeCount;
        public Luid Luid;
        public uint Attributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(out PerformanceInformation pPerformanceInformation, int cb);

    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupPrivilegeValue(string? lpSystemName, string lpName, out Luid lpLuid);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AdjustTokenPrivileges(IntPtr tokenHandle, [MarshalAs(UnmanagedType.Bool)] bool disableAllPrivileges, ref TokenPrivileges newState, uint bufferLength, IntPtr previousState, IntPtr returnLength);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int systemInformationClass, IntPtr systemInformation, int systemInformationLength);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
}
