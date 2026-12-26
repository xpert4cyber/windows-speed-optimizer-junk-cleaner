using System.Net;
using System.Text.Json;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Read-only CIS-aligned SOC & Cybersecurity Posture Auditor.
/// Audits Defender, Firewall, BitLocker, UAC, Secure Boot, TPM 2.0, VBS/HVCI,
/// SmartScreen, Controlled Folder Access, SMBv1, RDP/NLA, Hosts file integrity,
/// Listening TCP ports with Authenticode verification, and Startup persistence.
/// </summary>
public sealed class SocSecurityService
{
    private readonly WsocLogger _logger;
    private readonly StartupManagerService _startup;
    private readonly WindowsHardeningEngine _hardening;

    private static readonly HashSet<int> HighRiskExposedPorts = [21, 23, 135, 139, 445, 3389, 5900, 4444];

    public SocSecurityService(WsocLogger logger, StartupManagerService startup, WindowsHardeningEngine hardening)
    {
        _logger = logger;
        _startup = startup;
        _hardening = hardening;
    }

    public async Task<SecurityAuditResult> AuditAsync(SystemSnapshot snapshot, CancellationToken ct = default) =>
        await AuditAsync(snapshot, null, ct).ConfigureAwait(false);

    public async Task<SecurityAuditResult> AuditAsync(SystemSnapshot snapshot, LogsScanSummary? logsSummary, CancellationToken ct = default)
    {
        _logger.Section("SOC", "Running Lynis-Style Windows Security Auditing & Hardening Assessment");

        var defenderTask = QueryDefenderAsync(ct);
        var fwTask = QueryFirewallAsync(ct);
        var bitlockerTask = QueryBitLockerAsync(ct);
        var smbTask = QuerySmb1Async(ct);
        var portsTask = QueryListeningPortsAsync(ct);
        var startupTask = _startup.ListAllAsync(includeSignatures: true, ct);
        var tpmSbTask = QueryTpmAndSecureBootAsync(ct);
        var extTask = _hardening.RunExtendedHardeningChecksAsync(snapshot, logsSummary, ct);

        await Task.WhenAll(defenderTask, fwTask, bitlockerTask, smbTask, portsTask, startupTask, tpmSbTask, extTask).ConfigureAwait(false);

        var findings = new List<SecurityFinding>();
        var def = defenderTask.Result;
        var fw = fwTask.Result;

        // 1. Defender AV & Real-Time Protection
        findings.Add(new("DEF-RTP", "Endpoint Defense", "Windows Defender Real-Time Protection",
            def.RtpEnabled ? CheckStatus.Pass : CheckStatus.Fail,
            def.RtpEnabled ? "Enabled" : (def.AntivirusAvailable ? "Disabled" : "Third-Party / Unavailable"),
            "Enabled", "CIS 18.10.43",
            "Without active real-time AV protection, malware executes unchecked.",
            "Enable Real-Time Protection in Windows Security (or verify your enterprise EDR is healthy).",
            "windowsdefender://threatsettings"));

        var sigFresh = def.SignatureAgeDays >= 0 && def.SignatureAgeDays <= 3;
        findings.Add(new("DEF-SIG", "Endpoint Defense", "Defender Signature Freshness",
            def.AntivirusAvailable ? (sigFresh ? CheckStatus.Pass : CheckStatus.Warn) : CheckStatus.Info,
            def.SignatureAgeDays >= 0 ? $"{def.SignatureAgeDays} day(s) old" : "N/A",
            "<= 3 days old", "CIS Microsoft Defender",
            "Stale signatures increase exposure to newly published malware campaigns.",
            "Update definitions in Windows Security -> Virus & threat protection updates.",
            "windowsdefender://update"));

        findings.Add(new("DEF-TAMPER", "Endpoint Defense", "Tamper Protection",
            def.TamperEnabled ? CheckStatus.Pass : (def.AntivirusAvailable ? CheckStatus.Warn : CheckStatus.Info),
            def.TamperEnabled ? "Enabled" : "Disabled / Managed",
            "Enabled", "Microsoft Security Baseline",
            "Prevents malware or unauthorized scripts from turning off Defender protections.",
            "Enable Tamper Protection under Virus & threat protection settings.",
            "windowsdefender://threatsettings"));

        findings.Add(new("DEF-CFA", "Ransomware Defense", "Controlled Folder Access",
            def.CfaMode == 1 ? CheckStatus.Pass : CheckStatus.Info,
            def.CfaMode switch { 1 => "Enabled (Block)", 2 => "Audit Mode", _ => "Off (Default)" },
            "Enabled or Audit Mode", "MITRE T1486",
            "Blocks untrusted apps from encrypting Documents, Desktop, and Pictures.",
            "Optionally enable Controlled Folder Access in Windows Security -> Ransomware protection.",
            "windowsdefender://ransomwareprotection"));

        // 2. Firewall
        var fwAllOn = fw.QueryOk && fw.Domain && fw.Private && fw.Public;
        findings.Add(new("FW-ALL", "Network Defense", "Windows Defender Firewall (All Profiles)",
            !fw.QueryOk ? CheckStatus.Info : (fwAllOn ? CheckStatus.Pass : CheckStatus.Fail),
            !fw.QueryOk ? "Unavailable / Requires check" : $"Domain={(fw.Domain ? "On" : "OFF")}, Private={(fw.Private ? "On" : "OFF")}, Public={(fw.Public ? "On" : "OFF")}",
            "All 3 Profiles ON", "CIS 9.1 / 9.2 / 9.3",
            "Disabled firewall profiles expose listening local services to lateral movement.",
            "Enable all three Firewall profiles in Windows Security.",
            "windowsdefender://network"));

        // 3. UAC
        var enableLua = ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA") ?? 0;
        var consent = ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin") ?? 0;
        findings.Add(new("UAC-LUA", "Privilege Escalation", "User Account Control (UAC)",
            enableLua == 1 && consent >= 2 ? CheckStatus.Pass : (enableLua == 1 ? CheckStatus.Warn : CheckStatus.Fail),
            enableLua == 1 ? $"Enabled (PromptLevel={consent})" : "DISABLED",
            "Enabled (Level >= 2)", "CIS 2.3.17",
            "Weak or disabled UAC allows silent elevation by unprivileged processes.",
            "Set UAC slider to Default or Always Notify in Control Panel.",
            "ms-settings:privacy"));

        // 4. BitLocker
        findings.Add(new("ENC-BL", "Data Protection", "BitLocker / Device Encryption (OS Drive)",
            bitlockerTask.Result.IsEncrypted ? CheckStatus.Pass : CheckStatus.Warn,
            bitlockerTask.Result.StatusText,
            "Encrypted (Protection On)", "CIS 18.10.9",
            "Unencrypted OS drives expose all local files & credentials if a laptop/device is lost or stolen.",
            "Enable BitLocker or Device Encryption in Settings -> Privacy & security -> Device encryption.",
            "ms-settings:deviceencryption"));

        // 5. Secure Boot & TPM 2.0
        findings.Add(new("BOOT-SB", "Firmware Integrity", "UEFI Secure Boot",
            tpmSbTask.Result.SecureBoot ? CheckStatus.Pass : CheckStatus.Warn,
            tpmSbTask.Result.SecureBoot ? "Enabled" : "Disabled / Legacy",
            "Enabled", "CIS 18.10 / Anti-Cheat",
            "Prevents unsigned bootkits and kernel rootkits during early boot.",
            "Enable Secure Boot in UEFI/BIOS firmware settings.",
            null));

        findings.Add(new("BOOT-TPM", "Firmware Integrity", "TPM 2.0 Security Processor",
            tpmSbTask.Result.TpmReady ? CheckStatus.Pass : CheckStatus.Warn,
            tpmSbTask.Result.TpmReady ? "Present & Ready" : "Not Ready / Missing",
            "TPM 2.0 Ready", "Win11 / Anti-Cheat",
            "Required for BitLocker key sealing, Windows Hello, and modern anti-cheats.",
            "Enable fTPM / Intel PTT in UEFI/BIOS firmware.",
            "ms-settings:windowsdefender"));

        // 6. VBS / Memory Integrity (HVCI)
        var hvciOn = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") == 1;
        findings.Add(new("KERN-HVCI", "Kernel Security", "Core Isolation / Memory Integrity (HVCI)",
            hvciOn ? CheckStatus.Pass : CheckStatus.Warn,
            hvciOn ? "Enabled" : "Disabled",
            "Enabled (Recommended)", "Microsoft Baseline",
            "Protects Windows kernel memory from driver code-injection attacks (may carry 0-10% CPU trade-off in some games).",
            "Manage under Windows Security -> Device security -> Core isolation.",
            "windowsdefender://coreisolation"));

        // 7. SmartScreen
        var ss = ReadString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled") ?? "Warn";
        findings.Add(new("APP-SS", "Execution Control", "Windows Defender SmartScreen",
            !ss.Equals("Off", StringComparison.OrdinalIgnoreCase) ? CheckStatus.Pass : CheckStatus.Fail,
            ss, "Warn / Block", "CIS 18.10.27",
            "Blocks known phishing URLs and untrusted downloaded executables.",
            "Enable App & browser control -> Reputation-based protection.",
            "windowsdefender://appbrowser"));

        // 8. SMBv1
        findings.Add(new("NET-SMB1", "Lateral Movement", "Legacy SMBv1 Protocol",
            smbTask.Result is null ? CheckStatus.Info : (!smbTask.Result.Value ? CheckStatus.Pass : CheckStatus.Fail),
            smbTask.Result is null ? "Unavailable / Requires Admin Check" : (smbTask.Result.Value ? "ENABLED (CRITICAL RISK)" : "Disabled"),
            "Disabled", "MITRE T1210 / EternalBlue",
            "SMBv1 lacks modern encryption and is famously targeted by ransomware worms.",
            "Disable SMB 1.0/CIFS File Sharing Support in Windows Features.",
            null));

        // 9. RDP & NLA
        var rdpDenied = (ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server", "fDenyTSConnections") ?? 1) == 1;
        var nla = (ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp", "UserAuthentication") ?? 1) == 1;
        findings.Add(new("NET-RDP", "Remote Access", "Remote Desktop (RDP) & NLA",
            rdpDenied ? CheckStatus.Pass : (nla ? CheckStatus.Warn : CheckStatus.Fail),
            rdpDenied ? "Disabled (Reduced Attack Surface)" : (nla ? "Enabled with NLA" : "Enabled WITHOUT NLA!"),
            "Disabled or NLA Required", "MITRE T1021.001",
            "Exposed RDP without Network Level Authentication is a prime ransomware entry point.",
            "Disable RDP if unused, or enforce NLA + VPN/Firewall restrictions.",
            "ms-settings:remotedesktop"));

        // 10. Hosts file audit
        var customHosts = ReadCustomHostsEntries();
        findings.Add(new("NET-HOSTS", "DNS Integrity", "Windows Hosts File Integrity",
            customHosts.Count == 0 ? CheckStatus.Pass : CheckStatus.Info,
            customHosts.Count == 0 ? "Clean (default comments only)" : $"{customHosts.Count} custom entry/entries found",
            "Verify any custom redirects", "MITRE T1584",
            "Malicious software sometimes hijacks security/bank domains via the hosts file.",
            "Review custom hosts entries listed below to ensure they are intentional.",
            null));

        // 11. Windows Update Reboot Hygiene
        findings.Add(new("PATCH-REB", "Patch Hygiene", "Pending Security Update Reboot",
            !snapshot.PendingReboot ? CheckStatus.Pass : CheckStatus.Warn,
            snapshot.PendingReboot ? "Reboot Pending" : "Up to date (no pending reboot)",
            "No pending reboot", "CIS Patching",
            "Security patches do not take full effect until pending restarts complete.",
            "Restart Windows at your next convenience.",
            "ms-settings:windowsupdate"));

        // 12. Unsigned / Suspicious Startup Persistence summary
        var riskyStartups = startupTask.Result.Count(s => s.IsEnabled && (s.IsSuspiciousPath || s.SignatureStatus.Equals("NotSigned", StringComparison.OrdinalIgnoreCase)));
        findings.Add(new("PERSIST-RUN", "Persistence Defense", "Startup Entries Signature Hygiene",
            riskyStartups == 0 ? CheckStatus.Pass : CheckStatus.Warn,
            riskyStartups == 0 ? "No unsigned/temp-path startup items" : $"{riskyStartups} unsigned or Temp/AppData startup item(s)",
            "0 suspicious startup entries", "MITRE T1547.001",
            "Unsigned executables auto-launching from Temp/Downloads are common malware persistence.",
            "Inspect flagged items in WSOC's Startup & Persistence tab.",
            null));

        // Append all Lynis-style extended hardening checks
        findings.AddRange(extTask.Result);

        // Score calculation (Lynis-style Hardening Index 0-100)
        var scorable = findings.Where(f => f.Status is CheckStatus.Pass or CheckStatus.Warn or CheckStatus.Fail).ToList();
        var rawScore = scorable.Count == 0 ? 75 : (int)Math.Round(
            scorable.Sum(f => f.Status switch { CheckStatus.Pass => 100.0, CheckStatus.Warn => 55.0, CheckStatus.Fail => 10.0, _ => 80.0 }) / scorable.Count);
        rawScore = Math.Clamp(rawScore, 0, 100);

        var grade = rawScore switch
        {
            >= 90 => "A+",
            >= 82 => "A",
            >= 72 => "B",
            >= 60 => "C",
            _ => "D"
        };

        _logger.Ok("SOC", $"SOC Posture Score: {rawScore}/100 ({grade}) | {findings.Count(f => f.Status == CheckStatus.Pass)} passed, {findings.Count(f => f.Status == CheckStatus.Warn)} warn, {findings.Count(f => f.Status == CheckStatus.Fail)} fail.");

        return new SecurityAuditResult(
            rawScore,
            grade,
            findings,
            portsTask.Result,
            startupTask.Result,
            customHosts,
            DateTime.Now);
    }

    private static async Task<(bool AntivirusAvailable, bool RtpEnabled, bool TamperEnabled, int SignatureAgeDays, int CfaMode)> QueryDefenderAsync(CancellationToken ct)
    {
        const string script =
            "try { " +
            "  $s = Get-MpComputerStatus -EA Stop; $p = Get-MpPreference -EA SilentlyContinue; " +
            "  @{ Av=[bool]$s.AntivirusEnabled; Rtp=[bool]$s.RealTimeProtectionEnabled; Tamper=[bool]$s.IsTamperProtected; " +
            "     Age=[int]$s.AntivirusSignatureAge; Cfa=$(if($p){[int]$p.EnableControlledFolderAccess}else{0}) } | ConvertTo-Json -Compress " +
            "} catch { '{}' }";
        var res = await ProcessRunner.RunPowerShellAsync(script, 15_000, ct: ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(res.StdOut) ? "{}" : res.StdOut.Trim());
            var r = doc.RootElement;
            if (!r.TryGetProperty("Av", out var av)) return (false, false, false, -1, 0);
            return (
                av.GetBoolean(),
                r.TryGetProperty("Rtp", out var rtp) && rtp.GetBoolean(),
                r.TryGetProperty("Tamper", out var tp) && tp.GetBoolean(),
                r.TryGetProperty("Age", out var ag) ? ag.GetInt32() : -1,
                r.TryGetProperty("Cfa", out var cf) ? cf.GetInt32() : 0);
        }
        catch { return (false, false, false, -1, 0); }
    }

    private static async Task<(bool QueryOk, bool Domain, bool Private, bool Public)> QueryFirewallAsync(CancellationToken ct)
    {
        const string script =
            "try { $ps = Get-NetFirewallProfile -EA Stop; " +
            "  @{ D=[bool](($ps | Where-Object Name -eq 'Domain').Enabled); " +
            "     P=[bool](($ps | Where-Object Name -eq 'Private').Enabled); " +
            "     U=[bool](($ps | Where-Object Name -eq 'Public').Enabled) } | ConvertTo-Json -Compress " +
            "} catch { '{}' }";
        var res = await ProcessRunner.RunPowerShellAsync(script, 12_000, ct: ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(res.StdOut) ? "{}" : res.StdOut.Trim());
            var r = doc.RootElement;
            if (!r.TryGetProperty("D", out _)) return (false, false, false, false);
            return (true, r.GetProperty("D").GetBoolean(), r.GetProperty("P").GetBoolean(), r.GetProperty("U").GetBoolean());
        }
        catch { return (false, false, false, false); }
    }

    private static async Task<(bool IsEncrypted, string StatusText)> QueryBitLockerAsync(CancellationToken ct)
    {
        const string script =
            "try { $v = Get-BitLockerVolume -MountPoint $env:SystemDrive -EA Stop; " +
            "  if ($v.ProtectionStatus -eq 'On') { 'ON|Encrypted (Protection On, ' + $v.EncryptionPercentage + '%)' } " +
            "  else { 'OFF|' + $v.VolumeStatus + ' (Protection Off)' } " +
            "} catch { 'NA|Requires Admin / Unsupported' }";
        var res = await ProcessRunner.RunPowerShellAsync(script, 12_000, ct: ct).ConfigureAwait(false);
        var line = res.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "NA|Unavailable";
        var idx = line.IndexOf('|');
        return idx > 0 ? (line[..idx] == "ON", line[(idx + 1)..]) : (false, line);
    }

    private static async Task<bool?> QuerySmb1Async(CancellationToken ct)
    {
        const string script =
            "try { $s = Get-SmbServerConfiguration -EA Stop; if ($s.EnableSMB1Protocol) { '1' } else { '0' } } " +
            "catch { 'NA' }";
        var res = await ProcessRunner.RunPowerShellAsync(script, 10_000, ct: ct).ConfigureAwait(false);
        var trimmed = res.StdOut.Trim();
        if (trimmed.EndsWith("1", StringComparison.Ordinal)) return true;
        if (trimmed.EndsWith("0", StringComparison.Ordinal)) return false;
        return null;
    }

    private static async Task<(bool TpmReady, bool SecureBoot)> QueryTpmAndSecureBootAsync(CancellationToken ct)
    {
        var tpm = await ProcessRunner.RunPowerShellAsync(
            "try { $t = Get-Tpm -EA Stop; if ($t.TpmPresent -and $t.TpmReady) { '1' } else { '0' } } catch { '0' }",
            10_000, ct: ct).ConfigureAwait(false);
        var sb = await ProcessRunner.RunPowerShellAsync(
            "try { if (Confirm-SecureBootUEFI -EA Stop) { '1' } else { '0' } } catch { '0' }",
            10_000, ct: ct).ConfigureAwait(false);
        var sbOn = sb.StdOut.Trim().EndsWith("1", StringComparison.Ordinal) ||
                   (ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled") ?? 0) == 1;
        return (tpm.StdOut.Trim().EndsWith("1", StringComparison.Ordinal), sbOn);
    }

    private static async Task<IReadOnlyList<ListeningPortInfo>> QueryListeningPortsAsync(CancellationToken ct)
    {
        const string script =
            "try { " +
            "  $conns = Get-NetTCPConnection -State Listen -EA Stop | Sort-Object LocalPort -Unique | Select-Object -First 35; " +
            "  $out = @(); " +
            "  foreach ($c in $conns) { " +
            "    $proc = Get-Process -Id $c.OwningProcess -EA SilentlyContinue; " +
            "    $pName = if ($proc) { $proc.ProcessName } else { 'System' }; " +
            "    $pPath = try { if ($proc -and $proc.Path) { $proc.Path } else { '' } } catch { '' }; " +
            "    $sigSt = 'Unknown'; $pub = ''; " +
            "    if ($pPath -and (Test-Path -LiteralPath $pPath)) { " +
            "      try { $sig = Get-AuthenticodeSignature -LiteralPath $pPath -EA Stop; $sigSt = [string]$sig.Status; " +
            "            if ($sig.SignerCertificate) { $pub = $sig.SignerCertificate.Subject.Split(',')[0].Replace('CN=','') } } catch {} " +
            "    }; " +
            "    $out += @{ Protocol='TCP'; LocalAddress=[string]$c.LocalAddress; Port=[int]$c.LocalPort; Pid=[int]$c.OwningProcess; " +
            "               ProcessName=$pName; ExecutablePath=$pPath; SignatureStatus=$sigSt; Publisher=$pub } " +
            "  }; " +
            "  ConvertTo-Json -InputObject $out -Compress " +
            "} catch { Write-Output '[]' }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 25_000, ct: ct).ConfigureAwait(false);
        var json = res.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(json) || !json.StartsWith('[')) return [];

        try
        {
            var raw = JsonSerializer.Deserialize<List<PortRaw>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
            return raw.Select(r =>
            {
                var exposed = r.LocalAddress is "0.0.0.0" or "::";
                var risky = exposed && (HighRiskExposedPorts.Contains(r.Port) || (r.SignatureStatus ?? "").Equals("NotSigned", StringComparison.OrdinalIgnoreCase));
                return new ListeningPortInfo(
                    r.Protocol ?? "TCP", r.LocalAddress ?? "", r.Port, r.Pid,
                    r.ProcessName ?? "", r.ExecutablePath ?? "", r.SignatureStatus ?? "Unknown",
                    r.Publisher ?? "", risky);
            }).ToList();
        }
        catch { return []; }
    }

    public static IReadOnlyList<string> ReadCustomHostsEntries()
    {
        var list = new List<string>();
        try
        {
            var hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
            if (!File.Exists(hostsPath)) return list;
            foreach (var raw in File.ReadLines(hostsPath))
            {
                var line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith('#')) continue;
                list.Add(line);
            }
        }
        catch { }
        return list.Take(50).ToList();
    }

    private static int? ReadDword(RegistryKey root, string path, string name)
    {
        try
        {
            using var k = root.OpenSubKey(path);
            return k?.GetValue(name) is int i ? i : null;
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

    private sealed class PortRaw
    {
        public string? Protocol { get; set; }
        public string? LocalAddress { get; set; }
        public int Port { get; set; }
        public int Pid { get; set; }
        public string? ProcessName { get; set; }
        public string? ExecutablePath { get; set; }
        public string? SignatureStatus { get; set; }
        public string? Publisher { get; set; }
    }
}
