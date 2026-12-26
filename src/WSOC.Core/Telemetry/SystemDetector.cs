using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Telemetry;

public sealed class SystemDetector
{
    private ulong _prevIdle;
    private ulong _prevKernel;
    private ulong _prevUser;
    private bool _hasPrevCpu;

    public static bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public double SampleCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user))
            return 0;

        var idleVal = idle.ToUInt64();
        var kernelVal = kernel.ToUInt64();
        var userVal = user.ToUInt64();

        if (!_hasPrevCpu)
        {
            _prevIdle = idleVal;
            _prevKernel = kernelVal;
            _prevUser = userVal;
            _hasPrevCpu = true;
            return 0;
        }

        var dIdle = idleVal - _prevIdle;
        var dKernel = kernelVal - _prevKernel;
        var dUser = userVal - _prevUser;
        _prevIdle = idleVal;
        _prevKernel = kernelVal;
        _prevUser = userVal;

        var total = dKernel + dUser;
        if (total == 0) return 0;
        var busy = total > dIdle ? total - dIdle : 0;
        return Math.Round(Math.Clamp((busy * 100.0) / total, 0, 100), 1);
    }

    public static (double TotalGb, double AvailableGb, double UsedPercent) SampleMemory()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
            return (0, 0, 0);

        var totalGb = Math.Round(mem.ullTotalPhys / (1024d * 1024d * 1024d), 1);
        var availGb = Math.Round(mem.ullAvailPhys / (1024d * 1024d * 1024d), 1);
        var usedPct = Math.Round(((mem.ullTotalPhys - mem.ullAvailPhys) * 100.0) / mem.ullTotalPhys, 1);
        return (totalGb, availGb, usedPct);
    }

    public static (bool IsLaptop, bool OnAcPower, int? BatteryPercent) DetectPowerStatus()
    {
        if (!GetSystemPowerStatus(out var status))
            return (false, true, null);

        var noBattery = (status.BatteryFlag & 128) != 0 || status.BatteryFlag == 255;
        var isLaptop = !noBattery;
        var onAc = status.ACLineStatus == 1 || !isLaptop;
        int? pct = isLaptop && status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : null;
        return (isLaptop, onAc, pct);
    }

    public static (bool Pending, string[] Reasons) DetectPendingReboot()
    {
        var reasons = new List<string>();
        try
        {
            using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            if (cbs is not null) reasons.Add("Component Based Servicing (RebootPending)");
        }
        catch { }

        try
        {
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            if (wu is not null) reasons.Add("Windows Update (RebootRequired)");
        }
        catch { }

        try
        {
            using var sm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
            if (sm?.GetValue("PendingFileRenameOperations") is string[] ops && ops.Length > 0)
                reasons.Add($"Pending File Rename Operations ({ops.Length / 2} items)");
        }
        catch { }

        return (reasons.Count > 0, reasons.ToArray());
    }

    public static (string OsName, string Build, string DisplayVersion) ReadOsInfo()
    {
        var osName = "Windows";
        var build = Environment.OSVersion.Version.Build.ToString();
        var displayVer = "";

        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (cv is not null)
            {
                osName = cv.GetValue("ProductName")?.ToString() ?? "Windows";
                displayVer = cv.GetValue("DisplayVersion")?.ToString() ?? "";
                build = cv.GetValue("CurrentBuild")?.ToString() ?? build;
                var ubr = cv.GetValue("UBR")?.ToString();
                if (!string.IsNullOrEmpty(ubr))
                    build = $"{build}.{ubr}";

                if (int.TryParse(cv.GetValue("CurrentBuild")?.ToString(), out var bInt) &&
                    bInt >= 22000 && osName.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
                {
                    osName = Regex.Replace(osName, "Windows 10", "Windows 11", RegexOptions.IgnoreCase);
                }
            }
        }
        catch { }

        return (osName.Trim(), build, displayVer);
    }

    public static string ReadCpuName()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            return key?.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? "Unknown CPU";
        }
        catch
        {
            return "Unknown CPU";
        }
    }

    public static IReadOnlyList<DriveHealthInfo> ReadDrives()
    {
        var list = new List<DriveHealthInfo>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                var totalGb = Math.Round(d.TotalSize / (1024d * 1024d * 1024d), 1);
                var freeGb = Math.Round(d.AvailableFreeSpace / (1024d * 1024d * 1024d), 1);
                var pct = d.TotalSize > 0 ? Math.Round((d.AvailableFreeSpace * 100.0) / d.TotalSize, 1) : 0;
                list.Add(new DriveHealthInfo(
                    d.Name.TrimEnd('\\'),
                    string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Local Disk" : d.VolumeLabel,
                    d.DriveFormat,
                    totalGb,
                    freeGb,
                    pct,
                    pct < 15.0));
            }
            catch { }
        }
        return list;
    }

    public async Task<SystemSnapshot> CaptureSnapshotAsync(string wsocBaseDir, CancellationToken ct = default)
    {
        var (osName, build, dispVer) = ReadOsInfo();
        var cpuName = ReadCpuName();
        var (totalRam, availRam, ramPct) = SampleMemory();
        var (isLaptop, onAc, batPct) = DetectPowerStatus();
        var (pendingReboot, rebootReasons) = DetectPendingReboot();
        var drives = ReadDrives();

        var planTask = GetActivePowerPlanAsync(ct);
        var gpuTask = GetPrimaryGpuInfoAsync(ct);
        var disksTask = GetPhysicalDisksAsync(ct);
        var trimTask = BackupVaultService.QueryFsutilNumberAsync("DisableDeleteNotify", ct);

        await Task.WhenAll(planTask, gpuTask, disksTask, trimTask).ConfigureAwait(false);

        var (planGuid, planName) = planTask.Result;
        var (gpuName, gpuDriverVer, gpuDriverDate, gpuVramGb) = gpuTask.Result;
        var trimEnabled = trimTask.Result == "0" || string.IsNullOrEmpty(trimTask.Result);

        return new SystemSnapshot(
            OsName: $"{osName} {dispVer}".Trim(),
            OsBuild: build,
            DisplayVersion: dispVer,
            Architecture: RuntimeInformation.OSArchitecture.ToString(),
            HostName: Environment.MachineName,
            CpuName: cpuName,
            LogicalCores: Environment.ProcessorCount,
            TotalRamGb: totalRam,
            AvailableRamGb: availRam,
            RamUsedPercent: ramPct,
            GpuName: gpuName,
            GpuDriverVersion: gpuDriverVer,
            GpuDriverDate: gpuDriverDate,
            GpuVramGb: gpuVramGb,
            IsLaptop: isLaptop,
            OnAcPower: onAc,
            BatteryPercent: batPct,
            PowerRole: isLaptop ? (onAc ? "Laptop (AC)" : "Laptop (Battery)") : "Desktop (AC)",
            ActivePowerPlanGuid: planGuid,
            ActivePowerPlanName: planName,
            PendingReboot: pendingReboot,
            PendingRebootReasons: rebootReasons,
            Uptime: TimeSpan.FromMilliseconds(Environment.TickCount64),
            IsAdmin: IsAdministrator(),
            TrimEnabled: trimEnabled,
            WsocBaseDir: wsocBaseDir,
            Drives: drives,
            PhysicalDisks: disksTask.Result,
            CapturedAt: DateTime.Now);
    }

    public static async Task<(string Guid, string Name)> GetActivePowerPlanAsync(CancellationToken ct = default)
    {
        var res = await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("powercfg.exe"),
            ["/getactivescheme"],
            10_000,
            ct: ct).ConfigureAwait(false);

        var match = Regex.Match(res.StdOut, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]+)\)");
        if (match.Success)
            return (match.Groups[1].Value, match.Groups[2].Value.Trim());
        return ("", "Balanced / Firmware Managed");
    }

    public static async Task<(string Name, string DriverVersion, string DriverDate, double VramGb)> GetPrimaryGpuInfoAsync(CancellationToken ct = default)
    {
        const string script =
            "try { " +
            "  $g = Get-CimInstance Win32_VideoController -ErrorAction Stop | " +
            "       Sort-Object -Property @{E={[double]($_.AdapterRAM)}} -Descending | Select-Object -First 1; " +
            "  if ($g) { " +
            "    $dt = try { if ($g.DriverDate) { ([datetime]$g.DriverDate).ToString('yyyy-MM-dd') } else { '' } } catch { '' }; " +
            "    $vram = try { [math]::Round(([uint64]$g.AdapterRAM) / 1GB, 1) } catch { 0 }; " +
            "    @{ Name=[string]$g.Name; Ver=[string]$g.DriverVersion; Date=$dt; Vram=$vram } | ConvertTo-Json -Compress " +
            "  } else { '{}' } " +
            "} catch { '{}' }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 15_000, ct: ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(res.StdOut) ? "{}" : res.StdOut.Trim());
            var root = doc.RootElement;
            var name = root.TryGetProperty("Name", out var n) ? n.GetString() ?? "Unknown GPU" : "Unknown GPU";
            var ver = root.TryGetProperty("Ver", out var v) ? v.GetString() ?? "" : "";
            var dt = root.TryGetProperty("Date", out var d) ? d.GetString() ?? "" : "";
            var vram = root.TryGetProperty("Vram", out var vr) ? vr.GetDouble() : 0;
            return (name, ver, dt, vram);
        }
        catch
        {
            return ("Display Adapter", "", "", 0);
        }
    }

    public static async Task<IReadOnlyList<PhysicalDiskInfo>> GetPhysicalDisksAsync(CancellationToken ct = default)
    {
        const string script =
            "try { " +
            "  $disks = @(Get-PhysicalDisk -ErrorAction Stop | ForEach-Object { " +
            "    @{ FriendlyName=[string]$_.FriendlyName; MediaType=[string]$_.MediaType; " +
            "       HealthStatus=[string]$_.HealthStatus; OperationalStatus=[string]$_.OperationalStatus; " +
            "       SizeGb=[math]::Round([double]$_.Size / 1GB, 1); BusType=[string]$_.BusType } }); " +
            "  ConvertTo-Json -InputObject $disks -Compress " +
            "} catch { Write-Output '[]' }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 15_000, ct: ct).ConfigureAwait(false);
        var json = res.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(json) || !json.StartsWith('[')) return [];
        try
        {
            return JsonSerializer.Deserialize<List<PhysicalDiskInfo>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch
        {
            return [];
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public readonly ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
}
