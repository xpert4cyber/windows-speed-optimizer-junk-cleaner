using System.Text.Json;
using System.Text.RegularExpressions;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Safe, transparent Driver Center using only official Windows mechanisms:
/// Win32_PnPSignedDriver inventory, pnputil OEM Driver Store audit & backup export,
/// Windows Update Agent COM official WHQL driver scan/install, and verified NVIDIA/AMD/Intel portals.
/// </summary>
public sealed class DriverCenterService
{
    private readonly WsocLogger _logger;

    public DriverCenterService(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<DriverAuditResult> AuditDriversAsync(bool scanWindowsUpdate = false, CancellationToken ct = default)
    {
        var driversTask = QuerySignedDriversAsync(ct);
        var storeTask = QueryDriverStoreAsync(ct);
        var portalTask = BuildVendorPortalsAsync(ct);

        await Task.WhenAll(driversTask, storeTask, portalTask).ConfigureAwait(false);

        IReadOnlyList<WindowsUpdateDriverItem> wuUpdates = [];
        var wuStatus = "Click 'Scan Windows Update' to check for official WHQL driver updates.";
        if (scanWindowsUpdate)
        {
            (wuUpdates, wuStatus) = await ScanWindowsUpdateDriversAsync(ct).ConfigureAwait(false);
        }

        return new DriverAuditResult(
            driversTask.Result,
            portalTask.Result,
            storeTask.Result,
            wuUpdates,
            scanWindowsUpdate,
            wuStatus,
            DateTime.Now);
    }

    public async Task<(IReadOnlyList<WindowsUpdateDriverItem> Items, string Status)> ScanWindowsUpdateDriversAsync(CancellationToken ct = default)
    {
        _logger.Info("DRIVERS", "Searching Windows Update for official WHQL driver updates...");
        const string script =
            "try { " +
            "  $session = New-Object -ComObject Microsoft.Update.Session; " +
            "  $searcher = $session.CreateUpdateSearcher(); " +
            "  $res = $searcher.Search(\"IsInstalled=0 and Type='Driver' and IsHidden=0\"); " +
            "  $items = @(); " +
            "  foreach ($u in $res.Updates) { " +
            "    $items += @{ " +
            "      UpdateId=[string]$u.Identity.UpdateID; " +
            "      Title=[string]$u.Title; " +
            "      DriverClass=[string]$u.DriverClass; " +
            "      DriverModel=[string]$u.DriverModel; " +
            "      DriverVerDate=try{([datetime]$u.DriverVerDate).ToString('yyyy-MM-dd')}catch{''}; " +
            "      MaxSizeMb=[math]::Round(([double]$u.MaxDownloadSize)/1MB, 2); " +
            "      IsMandatory=[bool]$u.IsMandatory " +
            "    } " +
            "  }; " +
            "  Write-Output ('OK|' + (ConvertTo-Json -InputObject $items -Compress)) " +
            "} catch { Write-Output ('WARN|' + $_.Exception.Message) }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 90_000, ct: ct).ConfigureAwait(false);
        var last = res.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        if (last.StartsWith("OK|", StringComparison.Ordinal))
        {
            var json = last[3..].Trim();
            try
            {
                var list = string.IsNullOrWhiteSpace(json) || !json.StartsWith('[')
                    ? new List<WindowsUpdateDriverItem>()
                    : (JsonSerializer.Deserialize<List<WindowsUpdateDriverItem>>(json,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? []);
                var msg = list.Count == 0
                    ? "All Windows Update WHQL drivers appear up to date."
                    : $"Found {list.Count} official Windows Update driver package(s).";
                _logger.Ok("DRIVERS", msg);
                return (list, msg);
            }
            catch (Exception ex)
            {
                return ([], $"Could not parse Windows Update response: {ex.Message}");
            }
        }
        var err = last.StartsWith("WARN|", StringComparison.Ordinal)
            ? last[5..]
            : "Windows Update driver scan unavailable (check internet or Windows Update service).";
        _logger.Warn("DRIVERS", err);
        return ([], err);
    }

    public async Task<(bool Succeeded, string Message)> ExportDriverBackupAsync(string targetFolder, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(targetFolder))
            return (false, "Target folder is required.");
        if (PathSafetyGuard.IsProtectedRoot(targetFolder, _logger.WorkspaceDir))
            return (false, $"Refusing to export directly into protected system path '{targetFolder}'. Choose a dedicated backup folder.");

        try
        {
            Directory.CreateDirectory(targetFolder);
        }
        catch (Exception ex)
        {
            return (false, $"Cannot create backup directory: {ex.Message}");
        }

        _logger.Info("DRIVERS", $"Exporting installed third-party drivers via pnputil to: {targetFolder}");
        var res = await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("pnputil.exe"),
            ["/export-driver", "*", targetFolder],
            180_000,
            ct: ct).ConfigureAwait(false);

        var ok = res.ExitCode == 0 && !res.TimedOut;
        var msg = ok
            ? $"Driver backup exported successfully to {targetFolder}."
            : $"pnputil /export-driver exited with code {res.ExitCode} (Administrator privileges required).";
        _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, "DRIVERS", msg);
        return (ok, msg);
    }

    public async Task<(bool Succeeded, string Message)> InstallWingetPackageAsync(string wingetId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(wingetId) || !Regex.IsMatch(wingetId, @"^[A-Za-z0-9._+\-]+$"))
            return (false, "Invalid official package ID.");
        _logger.Info("DRIVERS", $"Launching WinGet install/upgrade for official package: {wingetId}");
        var res = await ProcessRunner.RunAsync(
            "winget.exe",
            ["install", "--id", wingetId, "--exact", "--accept-package-agreements", "--accept-source-agreements"],
            180_000,
            ct: ct).ConfigureAwait(false);
        var ok = res.ExitCode == 0 || res.StdOut.Contains("already installed", StringComparison.OrdinalIgnoreCase);
        var msg = ok ? $"Package {wingetId} installed or already up to date." : $"WinGet returned exit {res.ExitCode}: {res.StdOut.Split('\n').LastOrDefault()}";
        _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, "DRIVERS", msg);
        return (ok, msg);
    }

    private static async Task<IReadOnlyList<DriverRecord>> QuerySignedDriversAsync(CancellationToken ct)
    {
        const string script =
            "try { " +
            "  $classes = @('Display','Net','MEDIA','System','DiskDrive','SCSIAdapter','USB','Bluetooth'); " +
            "  $errMap = @{}; " +
            "  try { Get-CimInstance Win32_PnPEntity -Property DeviceID,ConfigManagerErrorCode -ErrorAction SilentlyContinue | ForEach-Object { if ($_.DeviceID) { $errMap[$_.DeviceID] = [int]$_.ConfigManagerErrorCode } } } catch {}; " +
            "  $rows = @(Get-CimInstance Win32_PnPSignedDriver -ErrorAction Stop | " +
            "    Where-Object { $_.DeviceName -and ($classes -contains $_.DeviceClass) } | " +
            "    Select-Object -First 120 | ForEach-Object { " +
            "      $dStr = ''; $age = -1; " +
            "      if ($_.DriverDate) { try { $dt = [datetime]$_.DriverDate; $dStr = $dt.ToString('yyyy-MM-dd'); $age = [int]((Get-Date) - $dt).TotalDays } catch {} }; " +
            "      $pCode = 0; if ($_.DeviceID -and $errMap.ContainsKey($_.DeviceID)) { $pCode = $errMap[$_.DeviceID] }; " +
            "      @{ DeviceName=[string]$_.DeviceName; DeviceClass=[string]$_.DeviceClass; Manufacturer=[string]$_.Manufacturer; " +
            "         Provider=[string]$_.DriverProviderName; DriverVersion=[string]$_.DriverVersion; DriverDate=$dStr; AgeDays=$age; " +
            "         IsSigned=[bool]$_.IsSigned; Signer=[string]$_.Signer; InfName=[string]$_.InfName; HardwareId=[string]$_.HardWareID; " +
            "         ProblemCode=$pCode } }); " +
            "  ConvertTo-Json -InputObject $rows -Compress " +
            "} catch { Write-Output '[]' }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 30_000, ct: ct).ConfigureAwait(false);
        var json = res.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(json) || !json.StartsWith('[')) return [];

        try
        {
            var raw = JsonSerializer.Deserialize<List<DriverRecordRaw>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];

            return raw
                .OrderBy(r => r.DeviceClass switch { "Display" => 0, "Net" => 1, "MEDIA" => 2, "SCSIAdapter" => 3, "DiskDrive" => 4, _ => 5 })
                .ThenBy(r => r.DeviceName)
                .Select(r =>
                {
                    var isKey = r.DeviceClass is "Display" or "Net" or "MEDIA";
                    var oldThreshold = r.DeviceClass == "Display" ? 180 : 730;
                    var needs = !r.IsSigned || r.ProblemCode != 0 || (isKey && r.AgeDays > oldThreshold && !(r.Provider ?? "").Equals("Microsoft", StringComparison.OrdinalIgnoreCase));
                    var reason = r.ProblemCode != 0 ? $"Device Error Code {r.ProblemCode}"
                        : !r.IsSigned ? "Unsigned Driver!"
                        : (isKey && r.AgeDays > oldThreshold && !(r.Provider ?? "").Equals("Microsoft", StringComparison.OrdinalIgnoreCase))
                            ? $"Older driver ({r.AgeDays} days old) — check vendor site"
                            : "Healthy / Signed";
                    return new DriverRecord(
                        r.DeviceName ?? "", r.DeviceClass ?? "", r.Manufacturer ?? "", r.Provider ?? "",
                        r.DriverVersion ?? "", r.DriverDate ?? "", r.AgeDays, r.IsSigned, r.Signer ?? "",
                        r.InfName ?? "", r.HardwareId ?? "", r.ProblemCode, needs, reason);
                }).ToList();
        }
        catch
        {
            return [];
        }
    }

    private static async Task<IReadOnlyList<DriverStorePackage>> QueryDriverStoreAsync(CancellationToken ct)
    {
        var res = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("pnputil.exe"), ["/enum-drivers"], 20_000, ct: ct).ConfigureAwait(false);
        var list = new List<DriverStorePackage>();
        if (res.ExitCode != 0 || string.IsNullOrWhiteSpace(res.StdOut)) return list;

        string pub = "", orig = "", prov = "", cls = "", ver = "", date = "";
        void Flush()
        {
            if (!string.IsNullOrWhiteSpace(pub))
                list.Add(new DriverStorePackage(pub, orig, prov, cls, ver, date));
            pub = orig = prov = cls = ver = date = "";
        }

        foreach (var line in res.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("Published Name", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                pub = AfterColon(trimmed);
            }
            else if (trimmed.StartsWith("Original Name", StringComparison.OrdinalIgnoreCase)) orig = AfterColon(trimmed);
            else if (trimmed.StartsWith("Provider Name", StringComparison.OrdinalIgnoreCase)) prov = AfterColon(trimmed);
            else if (trimmed.StartsWith("Class Name", StringComparison.OrdinalIgnoreCase)) cls = AfterColon(trimmed);
            else if (trimmed.StartsWith("Driver Version", StringComparison.OrdinalIgnoreCase))
            {
                var dv = AfterColon(trimmed);
                var m = Regex.Match(dv, @"(\S+)\s+(\S+)");
                if (m.Success) { date = m.Groups[1].Value; ver = m.Groups[2].Value; }
                else ver = dv;
            }
        }
        Flush();
        return list;
    }

    private static async Task<IReadOnlyList<DriverVendorPortal>> BuildVendorPortalsAsync(CancellationToken ct)
    {
        var gpuRes = await ProcessRunner.RunPowerShellAsync(
            "try { @(Get-CimInstance Win32_VideoController -EA Stop | Select-Object -ExpandProperty Name) -join '|' } catch { '' }",
            10_000, ct: ct).ConfigureAwait(false);
        var gpuNames = gpuRes.StdOut.Trim();

        var hasNvidiaApp = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVIDIA app")) ||
                           Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"NVIDIA Corporation\NVIDIA GeForce Experience"));
        var hasAmd = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"AMD\CNext"));
        var hasIntelDsa = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Intel\Driver and Support Assistant"));

        return
        [
            new("NVIDIA", ExtractMatch(gpuNames, "NVIDIA"), "https://www.nvidia.com/en-us/drivers/",
                "NVIDIA App", "XP8CLZL93F5Z4P", hasNvidiaApp),
            new("AMD", ExtractMatch(gpuNames, "AMD|Radeon"), "https://www.amd.com/en/support/download/drivers.html",
                "AMD Software: Adrenalin Edition", "", hasAmd),
            new("Intel", ExtractMatch(gpuNames, "Intel"), "https://www.intel.com/content/www/us/en/download-center/home.html",
                "Intel Driver & Support Assistant", "Intel.IntelDriverAndSupportAssistant", hasIntelDsa)
        ];
    }

    private static string ExtractMatch(string pipeNames, string regex)
    {
        foreach (var n in pipeNames.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Regex.IsMatch(n, regex, RegexOptions.IgnoreCase))
                return n.Trim();
        }
        return "Not detected";
    }

    private static string AfterColon(string s)
    {
        var idx = s.IndexOf(':');
        return idx >= 0 ? s[(idx + 1)..].Trim() : s.Trim();
    }

    private sealed class DriverRecordRaw
    {
        public string? DeviceName { get; set; }
        public string? DeviceClass { get; set; }
        public string? Manufacturer { get; set; }
        public string? Provider { get; set; }
        public string? DriverVersion { get; set; }
        public string? DriverDate { get; set; }
        public int AgeDays { get; set; }
        public bool IsSigned { get; set; }
        public string? Signer { get; set; }
        public string? InfName { get; set; }
        public string? HardwareId { get; set; }
        public int ProblemCode { get; set; }
    }
}
