using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Single-click Enterprise Windows DFIR / SOC / Threat Hunting Telemetry Engine.
/// Turns ON or OFF comprehensive Windows forensic logging natively inside WSOC.exe with:
/// - Pre-change JSON + auditpol rollback snapshot (1-click exact revert)
/// - 37 critical DFIR/SOC Event Log channels (1 GB / 512 MB / 256 MB, or SSD-safe Compact mode)
/// - Auto-enable safe Operational/Admin channels (excluding Debug/Trace)
/// - 27 Advanced Audit Policy subcategories (auditpol)
/// - Process command-line logging + PowerShell ScriptBlock/Module/Transcription (ACL-locked C:\PS_Transcripts)
/// - Microsoft Defender hardening &amp; 4 ASR rules (never weakens Defender on turn-off)
/// - Firewall allowed/dropped logging, AppIDSvc (AppLocker Audit), SMB auditing, RDP logging, WEF (Wecsvc)
/// - Optional Microsoft-Authenticode-verified Sysmon64 download &amp; install
/// - Circular logging default (safer than /rt:true retention lock; retention is opt-in)
/// </summary>
public sealed class EnterpriseLoggingService
{
    private readonly WsocLogger _logger;
    private readonly string _backupDir;
    private readonly string _backupJsonPath;
    private readonly string _auditBackupPath;

    public const long CriticalLogSizeBytes = 1_073_741_824L; // 1 GB
    public const long MediumLogSizeBytes = 536_870_912L;     // 512 MB
    public const long SmallLogSizeBytes = 268_435_456L;      // 256 MB

    public const long CompactCriticalBytes = 134_217_728L;   // 128 MB
    public const long CompactMediumBytes = 67_108_864L;      // 64 MB
    public const long CompactSmallBytes = 33_554_432L;       // 32 MB

    private const string SysmonExeUrl = "https://live.sysinternals.com/Sysmon64.exe";
    private const string SysmonCfgUrl = "https://raw.githubusercontent.com/olafhartong/sysmon-modular/master/sysmonconfig.xml";

    private const string CmdLineRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System\Audit";
    private const string PsPolicyBasePath = @"SOFTWARE\Policies\Microsoft\Windows\PowerShell";
    private const string RdpPolicyPath = @"SOFTWARE\Policies\Microsoft\Windows NT\Terminal Services";

    private sealed class SavedRegVal
    {
        public string SubKey { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Existed { get; set; }
        public string Kind { get; set; } = "DWord";
        public string Value { get; set; } = "";
    }

    private sealed class SavedChannelState
    {
        public string LogName { get; set; } = "";
        public bool Enabled { get; set; }
        public long MaxSizeBytes { get; set; }
        public bool Retention { get; set; }
    }

    private sealed class SavedServiceState
    {
        public string Name { get; set; } = "";
        public string StartType { get; set; } = "";
        public bool WasRunning { get; set; }
    }

    private sealed class EnterpriseLoggingBackup
    {
        public DateTime CreatedAt { get; set; }
        public string AuditBackupFile { get; set; } = "";
        public List<SavedChannelState> Channels { get; set; } = [];
        public List<SavedRegVal> RegistryValues { get; set; } = [];
        public List<SavedServiceState> Services { get; set; } = [];
        public bool? SmbAuditSmb1WasEnabled { get; set; }
        public bool FirewallLogDroppedWasEnabled { get; set; }
        public bool FirewallLogAllowedWasEnabled { get; set; }
        public List<string> AsrRulesAddedByWsoc { get; set; } = [];
        public bool CreatedPsTranscriptsDir { get; set; }
    }

    public static IReadOnlyList<string> CriticalDfirChannels { get; } =
    [
        // Core Windows
        "Security", "System", "Application", "Setup",
        // PowerShell
        "Windows PowerShell",
        "Microsoft-Windows-PowerShell/Admin",
        "Microsoft-Windows-PowerShell/Operational",
        // Sysmon
        "Microsoft-Windows-Sysmon/Operational",
        // WMI & Task Scheduler
        "Microsoft-Windows-WMI-Activity/Operational",
        "Microsoft-Windows-TaskScheduler/Operational",
        // Defender & Firewall
        "Microsoft-Windows-Windows Defender/Operational",
        "Microsoft-Windows-Windows Firewall With Advanced Security/Firewall",
        // SMB
        "Microsoft-Windows-SMBServer/Operational",
        "Microsoft-Windows-SMBClient/Operational",
        // RDP
        "Microsoft-Windows-TerminalServices-LocalSessionManager/Operational",
        "Microsoft-Windows-TerminalServices-RemoteConnectionManager/Operational",
        "Microsoft-Windows-RemoteDesktopServices-RdpCoreTS/Operational",
        // DNS
        "Microsoft-Windows-DNS-Client/Operational",
        "Microsoft-Windows-DNSServer/Audit",
        "Microsoft-Windows-DNSServer/Operational",
        // AppLocker
        "Microsoft-Windows-AppLocker/EXE and DLL",
        "Microsoft-Windows-AppLocker/MSI and Script",
        "Microsoft-Windows-AppLocker/Packaged app-Deployment",
        "Microsoft-Windows-AppLocker/Packaged app-Execution",
        // AMSI, Code Integrity, BITS
        "Microsoft-Antimalware-Scan-Interface/Operational",
        "Microsoft-Windows-CodeIntegrity/Operational",
        "Microsoft-Windows-Bits-Client/Operational",
        // Kernel
        "Microsoft-Windows-Kernel-General",
        "Microsoft-Windows-Kernel-Process",
        "Microsoft-Windows-Kernel-File",
        "Microsoft-Windows-Kernel-Network",
        "Microsoft-Windows-Kernel-Boot",
        // Network, Device / USB, Crash Reporting
        "Microsoft-Windows-TCPIP/Operational",
        "Microsoft-Windows-DriverFrameworks-UserMode/Operational",
        "Microsoft-Windows-Partition/Diagnostic",
        "Microsoft-Windows-Storage-ClassPnP/Operational",
        "Microsoft-Windows-WER-SystemErrorReporting/Operational"
    ];

    public static IReadOnlyList<string> AuditSubcategories { get; } =
    [
        "Logon", "Logoff", "Special Logon", "Other Logon/Logoff Events",
        "Account Lockout", "Credential Validation",
        "Kerberos Authentication Service", "Kerberos Service Ticket Operations",
        "Process Creation", "Process Termination",
        "File Share", "Detailed File Share", "File System", "Registry",
        "Removable Storage", "SAM", "Policy Change",
        "Privilege Use", "Sensitive Privilege Use",
        "Security Group Management", "User Account Management", "Computer Account Management",
        "Directory Service Access", "Directory Service Changes", "Directory Service Replication",
        "Plug and Play Events", "Handle Manipulation"
    ];

    public static IReadOnlyList<string> AsrRuleIds { get; } =
    [
        "56a863a9-875e-4185-98a7-b882c64b5ce5",
        "d4f940ab-401b-4efc-aadc-ad5f3c50688a",
        "3b576869-a4ec-4529-8536-b80a7769e899",
        "be9ba2d9-53ea-4cdc-84e5-9b1eeee46550"
    ];

    private static readonly string[] SampleStatusChannels =
    [
        "Microsoft-Windows-PowerShell/Operational",
        "Microsoft-Windows-WMI-Activity/Operational",
        "Microsoft-Windows-TaskScheduler/Operational",
        "Microsoft-Windows-SMBServer/Operational",
        "Microsoft-Windows-DNS-Client/Operational",
        "Microsoft-Windows-Sysmon/Operational"
    ];

    private static readonly HashSet<string> CoreProtectedOnDisable = new(StringComparer.OrdinalIgnoreCase)
    {
        "Security", "System", "Application", "Setup",
        "Microsoft-Windows-Windows Defender/Operational",
        "Microsoft-Windows-PowerShell/Operational",
        "Microsoft-Windows-Sysmon/Operational"
    };

    public EnterpriseLoggingService(WsocLogger logger)
    {
        _logger = logger;
        _backupDir = Path.Combine(logger.BackupsDir, "EnterpriseLogging");
        _backupJsonPath = Path.Combine(_backupDir, "enterprise_logging_backup.json");
        _auditBackupPath = Path.Combine(_backupDir, "auditpol_backup.csv");
    }

    public static long GetTargetLogSizeBytes(string logName, bool compactMode)
    {
        if (logName.Contains("Security", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("Sysmon", StringComparison.OrdinalIgnoreCase))
            return compactMode ? CompactCriticalBytes : CriticalLogSizeBytes;

        if (logName.Contains("PowerShell", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("SMB", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("DNS", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("RDP", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("RemoteDesktop", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("TerminalServices", StringComparison.OrdinalIgnoreCase) ||
            logName.Contains("Defender", StringComparison.OrdinalIgnoreCase))
            return compactMode ? CompactMediumBytes : MediumLogSizeBytes;

        return compactMode ? CompactSmallBytes : SmallLogSizeBytes;
    }

    public static bool IsChannelMatchForAutoEnable(string channelName)
    {
        if (string.IsNullOrWhiteSpace(channelName)) return false;
        var isOpOrAdmin = channelName.Contains("Operational", StringComparison.OrdinalIgnoreCase) ||
                          channelName.Contains("Admin", StringComparison.OrdinalIgnoreCase);
        var isDebugOrTrace = channelName.Contains("Debug", StringComparison.OrdinalIgnoreCase) ||
                             channelName.Contains("Trace", StringComparison.OrdinalIgnoreCase);
        return isOpOrAdmin && !isDebugOrTrace;
    }

    public async Task<EnterpriseLoggingStatus> InspectStatusAsync(CancellationToken ct = default)
    {
        var cmdLine = ReadRegDword(CmdLineRegPath, "ProcessCreationIncludeCmdLine_Enabled") == 1;
        var psSb = ReadRegDword($@"{PsPolicyBasePath}\ScriptBlockLogging", "EnableScriptBlockLogging") == 1;
        var psMod = ReadRegDword($@"{PsPolicyBasePath}\ModuleLogging", "EnableModuleLogging") == 1;
        var psTr = ReadRegDword($@"{PsPolicyBasePath}\Transcription", "EnableTranscripting") == 1;
        var rdpLog = ReadRegDword(RdpPolicyPath, "fEnableLogging") == 1;

        var enabledSamples = 0;
        foreach (var ch in SampleStatusChannels)
        {
            if (ct.IsCancellationRequested) break;
            var st = await QueryChannelStateAsync(ch, ct).ConfigureAwait(false);
            if (st is { Enabled: true }) enabledSamples++;
        }

        var fwTask = QueryFirewallLoggingAsync(ct);
        var sysmonTask = IsServiceInstalledAsync("Sysmon64", ct);
        var sysmon32Task = IsServiceInstalledAsync("Sysmon", ct);
        var wecTask = IsServiceRunningAsync("Wecsvc", ct);
        var appIdTask = IsServiceRunningAsync("AppIDSvc", ct);
        await Task.WhenAll(fwTask, sysmonTask, sysmon32Task, wecTask, appIdTask).ConfigureAwait(false);

        var fwOn = fwTask.Result.Dropped || fwTask.Result.Allowed;
        var sysmonOn = sysmonTask.Result || sysmon32Task.Result;
        var hasBackup = File.Exists(_backupJsonPath);

        var score = (cmdLine ? 1 : 0) + (psSb ? 1 : 0) + (psMod ? 1 : 0) + (psTr ? 1 : 0)
                    + (fwOn ? 1 : 0) + (rdpLog ? 1 : 0) + (enabledSamples >= 4 ? 2 : 0);

        var overall = (cmdLine && psSb && enabledSamples >= 4 && fwOn)
            ? "ACTIVE"
            : (score >= 2 ? "PARTIAL" : "OFF");

        return new EnterpriseLoggingStatus(
            OverallState: overall,
            EnabledSampleChannels: enabledSamples,
            TotalSampleChannels: SampleStatusChannels.Length,
            CmdLineLoggingEnabled: cmdLine,
            PowerShellScriptBlockEnabled: psSb,
            PowerShellModuleEnabled: psMod,
            PowerShellTranscriptionEnabled: psTr,
            FirewallLoggingEnabled: fwOn,
            RdpLoggingEnabled: rdpLog,
            SysmonInstalled: sysmonOn,
            WecsvcRunning: wecTask.Result,
            AppIdSvcRunning: appIdTask.Result,
            HasRollbackBackup: hasBackup,
            BackupPath: hasBackup ? _backupJsonPath : null,
            CheckedAt: DateTime.Now);
    }

    public async Task<EnterpriseLoggingResult> EnableAsync(
        EnterpriseLoggingOptions options,
        bool dryRun,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var details = new List<string>();
        int ok = 0, skip = 0, fail = 0;

        _logger.Section("DFIR-LOG", $"Enterprise Windows Telemetry Engine — ENABLE ({(dryRun ? "DRY-RUN PREVIEW" : "LIVE APPLY")})");

        if (!dryRun && !Telemetry.SystemDetector.IsAdministrator())
        {
            const string msg = "Administrator privileges are required to enable Enterprise Windows DFIR Logging.";
            _logger.Warn("DFIR-LOG", msg);
            details.Add("[WARN] " + msg);
            var stFail = await InspectStatusAsync(ct).ConfigureAwait(false);
            return new EnterpriseLoggingResult(true, false, 0, 1, 0, msg, details, stFail, sw.Elapsed);
        }

        // 1. Enumerate all Event Channels
        progress?.Report(new TaskProgressReport(5, "Enumerating all Windows Event Log channels..."));
        var allRes = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["el"], 25_000, ct: ct).ConfigureAwait(false);
        var allChannels = allRes.StdOut
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var allSet = allChannels.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var autoTargets = options.AutoEnableOperationalAdmin
            ? allChannels.Where(c => IsChannelMatchForAutoEnable(c) && !CriticalDfirChannels.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList()
            : [];

        // 2. Save rollback snapshot BEFORE any live changes
        if (!dryRun)
        {
            progress?.Report(new TaskProgressReport(10, "Creating pre-change rollback snapshot (channels, auditpol, registry, services)..."));
            await SaveRollbackBackupAsync(CriticalDfirChannels.Concat(autoTargets).Distinct(StringComparer.OrdinalIgnoreCase), ct).ConfigureAwait(false);
            details.Add($"[OK] Saved rollback snapshot -> {_backupJsonPath}");
            ok++;
        }

        // 3. Enable & size 37 Critical DFIR / SOC Channels
        progress?.Report(new TaskProgressReport(18, $"Configuring {CriticalDfirChannels.Count} critical DFIR/SOC Event Log channels..."));
        int critOn = 0, critMissing = 0, critFail = 0;
        foreach (var ch in CriticalDfirChannels)
        {
            ct.ThrowIfCancellationRequested();
            if (!allSet.Contains(ch))
            {
                critMissing++;
                continue;
            }
            var sizeBytes = GetTargetLogSizeBytes(ch, options.CompactLogSizing);
            if (dryRun) { critOn++; continue; }

            var en = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", ch, "/e:true"], 10_000, ct: ct).ConfigureAwait(false);
            var sz = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", ch, $"/ms:{sizeBytes}"], 10_000, ct: ct).ConfigureAwait(false);
            if (en.ExitCode == 0 || sz.ExitCode == 0) critOn++;
            else critFail++;
        }
        details.Add($"{(dryRun ? "[DRY-RUN]" : "[OK]")} Critical DFIR channels: {critOn} {(dryRun ? "would be enabled/sized" : "enabled/sized")} ({(options.CompactLogSizing ? "Compact 128/64/32 MB" : "Enterprise 1 GB/512 MB/256 MB")}), {critMissing} missing/optional, {critFail} failed.");
        if (critOn > 0) ok++; if (critFail > 0) fail++;

        // 4. Optional auto-enable safe Operational/Admin channels
        if (options.AutoEnableOperationalAdmin)
        {
            progress?.Report(new TaskProgressReport(34, $"Enabling {autoTargets.Count} safe Operational/Admin channels (excluding Debug/Trace)..."));
            int autoOk = 0, autoSkip = 0;
            foreach (var ch in autoTargets)
            {
                ct.ThrowIfCancellationRequested();
                if (dryRun) { autoOk++; continue; }
                var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", ch, "/e:true"], 6_000, ct: ct).ConfigureAwait(false);
                if (r.ExitCode == 0) autoOk++; else autoSkip++;
            }
            details.Add($"{(dryRun ? "[DRY-RUN]" : "[OK]")} Safe Operational/Admin channels: {autoOk} {(dryRun ? "would be enabled" : "enabled")}, {autoSkip} immutable/skipped.");
            ok++;
        }
        else
        {
            details.Add("[SKIP] Auto-enable extra Operational/Admin channels unchecked by user.");
            skip++;
        }

        // 5. Advanced Audit Policies (27 subcategories)
        progress?.Report(new TaskProgressReport(52, $"Applying {AuditSubcategories.Count} Advanced Audit Policy subcategories..."));
        int polOk = 0, polFail = 0;
        foreach (var sub in AuditSubcategories)
        {
            ct.ThrowIfCancellationRequested();
            if (dryRun) { polOk++; continue; }
            var r = await ProcessRunner.RunAsync(
                ProcessRunner.System32Tool("auditpol.exe"),
                ["/set", $"/subcategory:{sub}", "/success:enable", "/failure:enable"],
                8_000, ct: ct).ConfigureAwait(false);
            if (r.ExitCode == 0) polOk++; else polFail++;
        }
        details.Add($"{(dryRun ? "[DRY-RUN]" : "[OK]")} Advanced Audit Policies: {polOk}/{AuditSubcategories.Count} {(dryRun ? "would be set (Success+Failure)" : "enabled (Success+Failure)")}" + (polFail > 0 ? $" ({polFail} skipped/unsupported on edition)." : "."));
        if (polOk > 0) ok++;

        // 6. Process Command-Line & PowerShell Forensic Logging + RDP Logging
        progress?.Report(new TaskProgressReport(66, "Configuring Process CmdLine, PowerShell Forensics & RDP logging..."));
        if (dryRun)
        {
            details.Add("[DRY-RUN] Would enable ProcessCreationIncludeCmdLine_Enabled=1, PowerShell ScriptBlock/Module/Transcription (ACL-locked C:\\PS_Transcripts), and RDP fEnableLogging=1.");
            ok += 3;
        }
        else
        {
            var r1 = TrySetRegDword(CmdLineRegPath, "ProcessCreationIncludeCmdLine_Enabled", 1);
            details.Add(r1 ? "[OK] Process Command-Line Logging enabled." : "[WARN] Failed setting Process Command-Line Logging.");
            if (r1) ok++; else fail++;

            var psOk = TrySetRegDword($@"{PsPolicyBasePath}\ScriptBlockLogging", "EnableScriptBlockLogging", 1)
                       && TrySetRegDword($@"{PsPolicyBasePath}\ModuleLogging", "EnableModuleLogging", 1)
                       && TrySetRegDword($@"{PsPolicyBasePath}\Transcription", "EnableTranscripting", 1)
                       && TrySetRegString($@"{PsPolicyBasePath}\Transcription", "OutputDirectory", @"C:\PS_Transcripts");
            if (psOk)
            {
                await LockTranscriptsAclAsync(ct).ConfigureAwait(false);
                details.Add("[OK] PowerShell Forensics enabled (ScriptBlock, Module, Transcription -> ACL-locked C:\\PS_Transcripts).");
                ok++;
            }
            else
            {
                details.Add("[WARN] Failed enabling one or more PowerShell Forensic keys.");
                fail++;
            }

            var rRdp = TrySetRegDword(RdpPolicyPath, "fEnableLogging", 1);
            details.Add(rRdp ? "[OK] RDP Forensic Logging enabled." : "[WARN] Failed setting RDP fEnableLogging.");
            if (rRdp) ok++; else fail++;
        }

        // 7. Microsoft Defender Hardening & 4 ASR Rules
        progress?.Report(new TaskProgressReport(74, "Configuring Microsoft Defender telemetry & 4 ASR rules..."));
        if (dryRun)
        {
            details.Add("[DRY-RUN] Would enable Defender MAPSReporting=Advanced, SampleSubmission=1, NetworkProtection=Enabled, PUAProtection=Enabled & 4 ASR rules.");
            ok++;
        }
        else
        {
            var psCmd = "try { Set-MpPreference -DisableRealtimeMonitoring $false -MAPSReporting Advanced -SubmitSamplesConsent 1 -EnableNetworkProtection Enabled -PUAProtection Enabled -EA Stop; Write-Output 'DEF=OK' } catch { Write-Output ('DEF=SKIP:'+$_.Exception.Message) }; " +
                        "$ids=@('" + string.Join("','", AsrRuleIds) + "'); $ok=0; $sk=0; foreach($id in $ids){ try { Add-MpPreference -AttackSurfaceReductionRules_Ids $id -AttackSurfaceReductionRules_Actions Enabled -EA Stop; $ok++ } catch { $sk++ } }; Write-Output ('ASR='+$ok+'/'+$sk)";
            var defRes = await RunPowerShellAsync(psCmd, 25_000, ct).ConfigureAwait(false);
            details.Add(defRes.StdOut.Contains("DEF=OK", StringComparison.Ordinal)
                ? "[OK] Microsoft Defender telemetry & hardening enabled."
                : "[SKIP] Microsoft Defender preferences unavailable/managed by policy.");
            if (defRes.StdOut.Contains("DEF=OK", StringComparison.Ordinal)) ok++; else skip++;
            var asrLine = defRes.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(l => l.StartsWith("ASR=", StringComparison.Ordinal));
            details.Add(asrLine is not null ? $"[INFO] ASR Rules applied/skipped: {asrLine[4..]}." : "[SKIP] ASR rules unavailable.");
        }

        // 8. Firewall Logging, AppIDSvc, SMB Auditing, WEF (Wecsvc)
        progress?.Report(new TaskProgressReport(82, "Enabling Firewall logging, AppLocker Audit, SMB auditing & WEF..."));
        if (dryRun)
        {
            details.Add("[DRY-RUN] Would enable Firewall allowed/dropped logging, AppIDSvc (Automatic), SMB AuditSmb1Access, and Wecsvc (Automatic).");
            ok += 4;
        }
        else
        {
            var fwDrop = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "set", "allprofiles", "logging", "droppedconnections", "enable"], 10_000, ct: ct).ConfigureAwait(false);
            var fwAllow = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "set", "allprofiles", "logging", "allowedconnections", "enable"], 10_000, ct: ct).ConfigureAwait(false);
            if (fwDrop.ExitCode == 0 && fwAllow.ExitCode == 0) { details.Add("[OK] Firewall logging enabled (dropped + allowed connections)."); ok++; }
            else { details.Add("[WARN] Firewall logging partially failed."); fail++; }

            var appIdOk = await EnableAndStartServiceAsync("AppIDSvc", ct).ConfigureAwait(false);
            details.Add(appIdOk ? "[OK] AppLocker Audit Service (AppIDSvc) set Automatic & started." : "[SKIP] AppIDSvc unavailable or protected.");
            if (appIdOk) ok++; else skip++;

            var smbRes = await RunPowerShellAsync("try { Set-SmbServerConfiguration -AuditSmb1Access $true -Force -EA Stop; 'SMB=OK' } catch { 'SMB=SKIP' }", 15_000, ct).ConfigureAwait(false);
            if (smbRes.StdOut.Contains("SMB=OK", StringComparison.Ordinal)) { details.Add("[OK] SMBv1 Forensic Auditing enabled."); ok++; }
            else { details.Add("[SKIP] SMB auditing cmdlet unavailable on this Windows edition."); skip++; }

            var wecOk = await EnableAndStartServiceAsync("Wecsvc", ct).ConfigureAwait(false);
            details.Add(wecOk ? "[OK] Windows Event Forwarding (Wecsvc) set Automatic & started." : "[SKIP] Wecsvc could not start.");
            if (wecOk) ok++; else skip++;
        }

        // 9. Optional Sysmon64 download + Microsoft Authenticode check + install
        if (options.InstallSysmon)
        {
            progress?.Report(new TaskProgressReport(90, "Downloading & verifying Microsoft-signed Sysmon64..."));
            if (dryRun)
            {
                details.Add("[DRY-RUN] Would download Sysmon64.exe (Microsoft Sysinternals) + sysmonconfig.xml (olafhartong), verify Microsoft Authenticode signature, and run -accepteula -i.");
                ok++;
            }
            else
            {
                var (sysOk, sysMsg) = await InstallSysmonVerifiedAsync(ct).ConfigureAwait(false);
                details.Add((sysOk ? "[OK] " : "[WARN] ") + sysMsg);
                if (sysOk) ok++; else fail++;
            }
        }
        else
        {
            details.Add("[SKIP] Sysmon64 download/install unchecked (opt-in).");
            skip++;
        }

        // 10. Retention Mode (SAFE circular default; /rt:true only if explicitly checked!)
        if (options.EnableRetentionMode)
        {
            if (dryRun)
            {
                details.Add("[DRY-RUN] Would lock Security, System, Application in retention mode (/rt:true — stops overwriting when full!).");
            }
            else
            {
                int rtOk = 0;
                foreach (var core in new[] { "Security", "System", "Application" })
                {
                    var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", core, "/rt:true"], 8_000, ct: ct).ConfigureAwait(false);
                    if (r.ExitCode == 0) rtOk++;
                }
                details.Add($"[WARN] Archive Retention (/rt:true) enabled on {rtOk}/3 core logs — monitor size so logging never halts.");
                if (rtOk > 0) ok++;
            }
        }
        else
        {
            details.Add("[OK] Kept Circular overwrite mode (/rt:false) so Security/System logging never halts when full.");
        }

        progress?.Report(new TaskProgressReport(97, "Refreshing Enterprise Logging telemetry status..."));
        var statusAfter = await InspectStatusAsync(ct).ConfigureAwait(false);
        sw.Stop();

        var summary = dryRun
            ? $"Dry-Run Preview: Ready to configure {critOn} DFIR channels + {autoTargets.Count} Operational/Admin channels + {AuditSubcategories.Count} Audit Policies + PS/CmdLine/FW/Defender/SMB/RDP/WEF."
            : $"Enterprise DFIR Logging {(fail == 0 ? "ACTIVE" : "APPLIED WITH WARNINGS")} ({sw.Elapsed.TotalSeconds:N1}s): {ok} succeeded, {skip} skipped, {fail} failed. State: {statusAfter.OverallState}.";

        _logger.Log(dryRun ? LogLevel.DryRun : (fail == 0 ? LogLevel.Ok : LogLevel.Warn), "DFIR-LOG", summary);
        progress?.Report(new TaskProgressReport(100, summary));
        return new EnterpriseLoggingResult(true, dryRun, ok, skip, fail, summary, details, statusAfter, sw.Elapsed);
    }

    public async Task<EnterpriseLoggingResult> DisableAsync(
        bool dryRun,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var details = new List<string>();
        int ok = 0, skip = 0, fail = 0;

        _logger.Section("DFIR-LOG", $"Enterprise Windows Telemetry Engine — DISABLE / REVERT ({(dryRun ? "DRY-RUN PREVIEW" : "LIVE APPLY")})");

        if (!dryRun && !Telemetry.SystemDetector.IsAdministrator())
        {
            const string msg = "Administrator privileges are required to disable/revert Enterprise Windows DFIR Logging.";
            _logger.Warn("DFIR-LOG", msg);
            details.Add("[WARN] " + msg);
            var stFail = await InspectStatusAsync(ct).ConfigureAwait(false);
            return new EnterpriseLoggingResult(false, false, 0, 1, 0, msg, details, stFail, sw.Elapsed);
        }

        var hasBackup = File.Exists(_backupJsonPath);
        if (hasBackup)
        {
            progress?.Report(new TaskProgressReport(15, "Loading Enterprise Logging rollback snapshot..."));
            EnterpriseLoggingBackup? bkp = null;
            try { bkp = JsonSerializer.Deserialize<EnterpriseLoggingBackup>(await File.ReadAllTextAsync(_backupJsonPath, ct).ConfigureAwait(false)); }
            catch { }

            if (bkp is not null)
            {
                if (dryRun)
                {
                    details.Add($"[DRY-RUN] Would restore {bkp.Channels.Count} Event Log channel(s), auditpol snapshot, {bkp.RegistryValues.Count} registry value(s), {bkp.Services.Count} service(s), Firewall logging & SMB audit flag.");
                    details.Add("[OK] Core logs (Security, System, Application, Setup, Defender, PowerShell/Op, Sysmon) and Defender Real-Time Monitoring stay PROTECTED ON.");
                    var stDry = await InspectStatusAsync(ct).ConfigureAwait(false);
                    return new EnterpriseLoggingResult(false, true, 1, 0, 0, $"Dry-Run Preview: Ready to revert from snapshot ({bkp.CreatedAt:yyyy-MM-dd HH:mm}).", details, stDry, sw.Elapsed);
                }

                // 1. Restore Channels
                progress?.Report(new TaskProgressReport(28, $"Restoring {bkp.Channels.Count} Event Log channel(s)..."));
                int chOk = 0;
                foreach (var c in bkp.Channels)
                {
                    ct.ThrowIfCancellationRequested();
                    var keepOn = CoreProtectedOnDisable.Contains(c.LogName) || c.Enabled;
                    var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", c.LogName, $"/e:{(keepOn ? "true" : "false")}"], 6_000, ct: ct).ConfigureAwait(false);
                    if (c.MaxSizeBytes >= 1_052_672)
                        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", c.LogName, $"/ms:{c.MaxSizeBytes}"], 6_000, ct: ct).ConfigureAwait(false);
                    await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", c.LogName, $"/rt:{(c.Retention ? "true" : "false")}"], 6_000, ct: ct).ConfigureAwait(false);
                    if (r.ExitCode == 0) chOk++;
                }
                details.Add($"[OK] Restored {chOk}/{bkp.Channels.Count} Event Log channel(s) (core security logs kept ON).");
                ok++;

                // 2. Restore auditpol
                progress?.Report(new TaskProgressReport(52, "Restoring prior Audit Policy configuration..."));
                if (!string.IsNullOrEmpty(bkp.AuditBackupFile) && File.Exists(bkp.AuditBackupFile))
                {
                    var ap = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("auditpol.exe"), ["/restore", $"/file:{bkp.AuditBackupFile}"], 15_000, ct: ct).ConfigureAwait(false);
                    if (ap.ExitCode == 0) { details.Add("[OK] Restored prior Advanced Audit Policies."); ok++; }
                    else { details.Add($"[WARN] auditpol /restore exited {ap.ExitCode}."); fail++; }
                }
                else { skip++; }

                // 3. Restore Registry values
                progress?.Report(new TaskProgressReport(68, "Restoring Command-Line, PowerShell & RDP registry settings..."));
                int regOk = 0;
                foreach (var rv in bkp.RegistryValues)
                {
                    try
                    {
                        using var key = Registry.LocalMachine.CreateSubKey(rv.SubKey, writable: true);
                        if (key is null) continue;
                        if (!rv.Existed) key.DeleteValue(rv.Name, throwOnMissingValue: false);
                        else if (rv.Kind == "DWord" && int.TryParse(rv.Value, out var dw)) key.SetValue(rv.Name, dw, RegistryValueKind.DWord);
                        else key.SetValue(rv.Name, rv.Value, RegistryValueKind.String);
                        regOk++;
                    }
                    catch { fail++; }
                }
                details.Add($"[OK] Restored {regOk} forensic logging registry setting(s).");
                if (regOk > 0) ok++;

                // 4. Restore Firewall, SMB, ASR rules added by WSOC, and Services
                progress?.Report(new TaskProgressReport(84, "Restoring Firewall logging, SMB audit, ASR & services..."));
                await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "set", "allprofiles", "logging", "droppedconnections", bkp.FirewallLogDroppedWasEnabled ? "enable" : "disable"], 10_000, ct: ct).ConfigureAwait(false);
                await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "set", "allprofiles", "logging", "allowedconnections", bkp.FirewallLogAllowedWasEnabled ? "enable" : "disable"], 10_000, ct: ct).ConfigureAwait(false);
                details.Add("[OK] Restored Windows Firewall logging settings.");
                ok++;

                if (bkp.SmbAuditSmb1WasEnabled.HasValue)
                {
                    var val = bkp.SmbAuditSmb1WasEnabled.Value ? "$true" : "$false";
                    await RunPowerShellAsync($"try {{ Set-SmbServerConfiguration -AuditSmb1Access {val} -Force -EA Stop }} catch {{}}", 12_000, ct).ConfigureAwait(false);
                    details.Add($"[OK] Restored SMB AuditSmb1Access={bkp.SmbAuditSmb1WasEnabled.Value}.");
                }
                if (bkp.AsrRulesAddedByWsoc.Count > 0)
                {
                    var ids = string.Join("','", bkp.AsrRulesAddedByWsoc);
                    await RunPowerShellAsync($"foreach($id in @('{ids}')){{ try {{ Remove-MpPreference -AttackSurfaceReductionRules_Ids $id -EA SilentlyContinue }} catch {{}} }}", 15_000, ct).ConfigureAwait(false);
                    details.Add($"[OK] Removed {bkp.AsrRulesAddedByWsoc.Count} ASR rule(s) previously added by WSOC (Defender Real-Time kept ON).");
                }

                foreach (var svc in bkp.Services)
                {
                    var startArg = svc.StartType.Equals("Automatic", StringComparison.OrdinalIgnoreCase) ? "auto"
                        : (svc.StartType.Equals("Disabled", StringComparison.OrdinalIgnoreCase) ? "disabled" : "demand");
                    await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["config", svc.Name, "start=", startArg], 8_000, ct: ct).ConfigureAwait(false);
                    if (!svc.WasRunning)
                        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("net.exe"), ["stop", svc.Name, "/y"], 10_000, ct: ct).ConfigureAwait(false);
                }
                details.Add("[OK] Restored AppIDSvc & Wecsvc service modes.");
                ok++;

                var stAfter = await InspectStatusAsync(ct).ConfigureAwait(false);
                sw.Stop();
                var msg = $"Enterprise DFIR Logging reverted from snapshot ({sw.Elapsed.TotalSeconds:N1}s): {ok} restored, {fail} warning(s). State: {stAfter.OverallState}.";
                _logger.Ok("DFIR-LOG", msg);
                progress?.Report(new TaskProgressReport(100, msg));
                return new EnterpriseLoggingResult(false, false, ok, skip, fail, msg, details, stAfter, sw.Elapsed);
            }
        }

        // Fallback when no backup snapshot exists: safely disable extra forensic settings while protecting core OS/SOC logs
        progress?.Report(new TaskProgressReport(30, "No snapshot found — safely turning off extra enterprise logging..."));
        if (dryRun)
        {
            details.Add("[DRY-RUN] Would disable CmdLine logging, PowerShell ScriptBlock/Module/Transcription, RDP fEnableLogging, Firewall allowed/dropped logs, SMB AuditSmb1Access, Wecsvc/AppIDSvc -> Manual, and extra Operational/Admin channels (keeping core Security/System/Application/Setup/Defender/Sysmon ON).");
            var stDry = await InspectStatusAsync(ct).ConfigureAwait(false);
            return new EnterpriseLoggingResult(false, true, 1, 0, 0, "Dry-Run Preview: Ready to safely disable extra enterprise logging (core logs protected).", details, stDry, sw.Elapsed);
        }

        TrySetRegDword(CmdLineRegPath, "ProcessCreationIncludeCmdLine_Enabled", 0);
        TrySetRegDword($@"{PsPolicyBasePath}\ScriptBlockLogging", "EnableScriptBlockLogging", 0);
        TrySetRegDword($@"{PsPolicyBasePath}\ModuleLogging", "EnableModuleLogging", 0);
        TrySetRegDword($@"{PsPolicyBasePath}\Transcription", "EnableTranscripting", 0);
        TrySetRegDword(RdpPolicyPath, "fEnableLogging", 0);
        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "set", "allprofiles", "logging", "droppedconnections", "disable"], 10_000, ct: ct).ConfigureAwait(false);
        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "set", "allprofiles", "logging", "allowedconnections", "disable"], 10_000, ct: ct).ConfigureAwait(false);
        await RunPowerShellAsync("try { Set-SmbServerConfiguration -AuditSmb1Access $false -Force -EA Stop } catch {}", 12_000, ct).ConfigureAwait(false);
        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["config", "Wecsvc", "start=", "demand"], 8_000, ct: ct).ConfigureAwait(false);
        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("net.exe"), ["stop", "Wecsvc", "/y"], 10_000, ct: ct).ConfigureAwait(false);
        details.Add("[OK] Turned off CmdLine, PowerShell Forensics, RDP, Firewall, SMB audit & Wecsvc (Defender Real-Time & core logs kept ON).");
        ok++;

        var statusFallback = await InspectStatusAsync(ct).ConfigureAwait(false);
        sw.Stop();
        var sumFb = $"Enterprise extra logging turned OFF safely ({sw.Elapsed.TotalSeconds:N1}s). State: {statusFallback.OverallState}.";
        _logger.Ok("DFIR-LOG", sumFb);
        progress?.Report(new TaskProgressReport(100, sumFb));
        return new EnterpriseLoggingResult(false, false, ok, skip, fail, sumFb, details, statusFallback, sw.Elapsed);
    }

    private async Task SaveRollbackBackupAsync(IEnumerable<string> channels, CancellationToken ct)
    {
        Directory.CreateDirectory(_backupDir);
        if (File.Exists(_backupJsonPath)) return; // keep original pre-enterprise baseline intact across re-toggles!

        var bkp = new EnterpriseLoggingBackup
        {
            CreatedAt = DateTime.Now,
            AuditBackupFile = _auditBackupPath,
            CreatedPsTranscriptsDir = !Directory.Exists(@"C:\PS_Transcripts")
        };

        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("auditpol.exe"), ["/backup", $"/file:{_auditBackupPath}"], 15_000, ct: ct).ConfigureAwait(false);

        foreach (var ch in channels)
        {
            var st = await QueryChannelStateAsync(ch, ct).ConfigureAwait(false);
            if (st is not null) bkp.Channels.Add(st);
        }

        bkp.RegistryValues.Add(CaptureReg(CmdLineRegPath, "ProcessCreationIncludeCmdLine_Enabled"));
        bkp.RegistryValues.Add(CaptureReg($@"{PsPolicyBasePath}\ScriptBlockLogging", "EnableScriptBlockLogging"));
        bkp.RegistryValues.Add(CaptureReg($@"{PsPolicyBasePath}\ModuleLogging", "EnableModuleLogging"));
        bkp.RegistryValues.Add(CaptureReg($@"{PsPolicyBasePath}\Transcription", "EnableTranscripting"));
        bkp.RegistryValues.Add(CaptureReg($@"{PsPolicyBasePath}\Transcription", "OutputDirectory"));
        bkp.RegistryValues.Add(CaptureReg(RdpPolicyPath, "fEnableLogging"));

        var fw = await QueryFirewallLoggingAsync(ct).ConfigureAwait(false);
        bkp.FirewallLogDroppedWasEnabled = fw.Dropped;
        bkp.FirewallLogAllowedWasEnabled = fw.Allowed;

        var psMeta = await RunPowerShellAsync(
            "$s=try{(Get-SmbServerConfiguration -EA Stop).AuditSmb1Access}catch{'NULL'}; Write-Output ('SMB='+$s); " +
            "$a=try{(Get-MpPreference -EA Stop).AttackSurfaceReductionRules_Ids -join ','}catch{''}; Write-Output ('ASR='+$a)",
            12_000, ct).ConfigureAwait(false);
        foreach (var line in psMeta.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("SMB=True", StringComparison.OrdinalIgnoreCase)) bkp.SmbAuditSmb1WasEnabled = true;
            else if (line.StartsWith("SMB=False", StringComparison.OrdinalIgnoreCase)) bkp.SmbAuditSmb1WasEnabled = false;
            else if (line.StartsWith("ASR=", StringComparison.Ordinal))
            {
                var existing = line[4..].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                bkp.AsrRulesAddedByWsoc = AsrRuleIds.Where(id => !existing.Contains(id)).ToList();
            }
        }

        foreach (var sName in new[] { "AppIDSvc", "Wecsvc" })
        {
            var qc = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["qc", sName], 6_000, ct: ct).ConfigureAwait(false);
            var start = qc.StdOut.Contains("AUTO_START", StringComparison.OrdinalIgnoreCase) ? "Automatic"
                : (qc.StdOut.Contains("DISABLED", StringComparison.OrdinalIgnoreCase) ? "Disabled" : "Manual");
            var run = await IsServiceRunningAsync(sName, ct).ConfigureAwait(false);
            bkp.Services.Add(new SavedServiceState { Name = sName, StartType = start, WasRunning = run });
        }

        var json = JsonSerializer.Serialize(bkp, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_backupJsonPath, json, ct).ConfigureAwait(false);
    }

    private static async Task<SavedChannelState?> QueryChannelStateAsync(string logName, CancellationToken ct)
    {
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["gl", logName], 6_000, ct: ct).ConfigureAwait(false);
        if (r.ExitCode != 0) return null;
        var enabled = false;
        long maxSize = 0;
        var retention = false;
        foreach (var raw in r.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.StartsWith("enabled:", StringComparison.OrdinalIgnoreCase))
                enabled = line[8..].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
            else if (line.StartsWith("maxSize:", StringComparison.OrdinalIgnoreCase))
                long.TryParse(line[8..].Trim(), out maxSize);
            else if (line.StartsWith("retention:", StringComparison.OrdinalIgnoreCase))
                retention = line[10..].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        return new SavedChannelState { LogName = logName, Enabled = enabled, MaxSizeBytes = maxSize, Retention = retention };
    }

    private static async Task<(bool Dropped, bool Allowed)> QueryFirewallLoggingAsync(CancellationToken ct)
    {
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["advfirewall", "show", "allprofiles", "logging"], 8_000, ct: ct).ConfigureAwait(false);
        var dropped = false;
        var allowed = false;
        foreach (var raw in r.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.Contains("LogDroppedConnections", StringComparison.OrdinalIgnoreCase) && raw.Contains("Enable", StringComparison.OrdinalIgnoreCase))
                dropped = true;
            if (raw.Contains("LogAllowedConnections", StringComparison.OrdinalIgnoreCase) && raw.Contains("Enable", StringComparison.OrdinalIgnoreCase))
                allowed = true;
        }
        return (dropped, allowed);
    }

    private static async Task<bool> IsServiceInstalledAsync(string name, CancellationToken ct)
    {
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["query", name], 5_000, ct: ct).ConfigureAwait(false);
        return r.ExitCode == 0;
    }

    private static async Task<bool> IsServiceRunningAsync(string name, CancellationToken ct)
    {
        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["query", name], 5_000, ct: ct).ConfigureAwait(false);
        return r.ExitCode == 0 && r.StdOut.Contains("RUNNING", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<bool> EnableAndStartServiceAsync(string name, CancellationToken ct)
    {
        var c = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["config", name, "start=", "auto"], 6_000, ct: ct).ConfigureAwait(false);
        var s = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("net.exe"), ["start", name], 10_000, ct: ct).ConfigureAwait(false);
        return c.ExitCode == 0 || s.ExitCode == 0 || await IsServiceRunningAsync(name, ct).ConfigureAwait(false);
    }

    private static async Task LockTranscriptsAclAsync(CancellationToken ct)
    {
        const string dir = @"C:\PS_Transcripts";
        Directory.CreateDirectory(dir);
        // Restrict strictly to SYSTEM (S-1-5-18) and Administrators (S-1-5-32-544) — prevents credential leaks!
        await ProcessRunner.RunAsync(
            ProcessRunner.System32Tool("icacls.exe"),
            [dir, "/inheritance:r", "/grant:r", "*S-1-5-18:(OI)(CI)F", "*S-1-5-32-544:(OI)(CI)F"],
            8_000, ct: ct).ConfigureAwait(false);
    }

    private static async Task<(bool Ok, string Message)> InstallSysmonVerifiedAsync(CancellationToken ct)
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "WSOC_Sysmon_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        var exePath = Path.Combine(tmpDir, "Sysmon64.exe");
        var cfgPath = Path.Combine(tmpDir, "sysmonconfig.xml");

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(35) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("WSOC-Enterprise/3.0");
            var exeBytes = await http.GetByteArrayAsync(SysmonExeUrl, ct).ConfigureAwait(false);
            var cfgBytes = await http.GetByteArrayAsync(SysmonCfgUrl, ct).ConfigureAwait(false);
            await File.WriteAllBytesAsync(exePath, exeBytes, ct).ConfigureAwait(false);
            await File.WriteAllBytesAsync(cfgPath, cfgBytes, ct).ConfigureAwait(false);

            // Verify Microsoft Authenticode signature BEFORE executing!
            var sigCheck = await RunPowerShellAsync(
                $"$s=Get-AuthenticodeSignature -LiteralPath '{exePath.Replace("'", "''")}'; " +
                "if($s.Status -eq 'Valid' -and $s.SignerCertificate.Subject -match 'Microsoft'){ 'SIG=OK' } else { 'SIG=BAD:'+$s.Status }",
                15_000, ct).ConfigureAwait(false);
            if (!sigCheck.StdOut.Contains("SIG=OK", StringComparison.Ordinal))
                return (false, $"Sysmon64.exe signature check failed ({sigCheck.StdOut.Trim()}) — aborted safely.");

            var run = await ProcessRunner.RunAsync(exePath, ["-accepteula", "-i", cfgPath], 60_000, ct: ct).ConfigureAwait(false);
            if (run.ExitCode == 0)
                return (true, "Sysmon64 (Microsoft-signed) installed with olafhartong/sysmon-modular config.");

            // If already installed, update config cleanly with -c
            var upd = await ProcessRunner.RunAsync(exePath, ["-c", cfgPath], 45_000, ct: ct).ConfigureAwait(false);
            return upd.ExitCode == 0
                ? (true, "Sysmon64 already installed — updated config cleanly (-c).")
                : (false, $"Sysmon64 exited {run.ExitCode} / update exited {upd.ExitCode}.");
        }
        catch (Exception ex)
        {
            return (false, $"Sysmon64 download/install failed: {ex.Message}");
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    private static SavedRegVal CaptureReg(string subKey, string name)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(subKey, writable: false);
            var val = k?.GetValue(name);
            if (k is null || val is null) return new SavedRegVal { SubKey = subKey, Name = name, Existed = false };
            var kind = k.GetValueKind(name);
            return new SavedRegVal { SubKey = subKey, Name = name, Existed = true, Kind = kind.ToString(), Value = val.ToString() ?? "" };
        }
        catch
        {
            return new SavedRegVal { SubKey = subKey, Name = name, Existed = false };
        }
    }

    private static int? ReadRegDword(string subKey, string name)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(subKey, writable: false);
            var v = k?.GetValue(name);
            return v is int i ? i : null;
        }
        catch { return null; }
    }

    private static bool TrySetRegDword(string subKey, string name, int value)
    {
        try
        {
            using var k = Registry.LocalMachine.CreateSubKey(subKey, writable: true);
            k?.SetValue(name, value, RegistryValueKind.DWord);
            return k is not null;
        }
        catch { return false; }
    }

    private static bool TrySetRegString(string subKey, string name, string value)
    {
        try
        {
            using var k = Registry.LocalMachine.CreateSubKey(subKey, writable: true);
            k?.SetValue(name, value, RegistryValueKind.String);
            return k is not null;
        }
        catch { return false; }
    }

    private static Task<ProcessExecutionResult> RunPowerShellAsync(string script, int timeoutMs, CancellationToken ct) =>
        ProcessRunner.RunAsync(
            ProcessRunner.System32Tool(@"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script],
            timeoutMs, ct: ct);
}
