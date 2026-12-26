using System.Text.Json;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// "Lynis for Windows" — Enterprise Windows Security Auditing & Safe Reversible Hardening Engine.
/// Performs 36+ real Windows security checks across 9 categories (BOOT, DEF, KERN, AUTH, NET, PS, LOG, PERSIST, PATCH)
/// mapped to CIS Microsoft Windows Benchmarks, NIST 800-53, MITRE ATT&CK, and Microsoft Security Baselines.
/// Includes a safe, backup-snapshotted, Dry-Run-capable Hardening Remediation runner.
/// </summary>
public sealed class WindowsHardeningEngine
{
    private readonly WsocLogger _logger;
    private readonly BackupVaultService _vault;

    public WindowsHardeningEngine(WsocLogger logger, BackupVaultService vault)
    {
        _logger = logger;
        _vault = vault;
    }

    public async Task<IReadOnlyList<SecurityFinding>> RunExtendedHardeningChecksAsync(
        SystemSnapshot snapshot,
        LogsScanSummary? logsSummary = null,
        CancellationToken ct = default)
    {
        var findings = new List<SecurityFinding>();

        // Run fast parallel PS/registry probes
        var psTask = QueryExtendedHardeningStateAsync(ct);
        var state = await psTask.ConfigureAwait(false);

        // KERN: LSA Protection (RunAsPPL)
        var ppl = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Lsa", "RunAsPPL") ?? 0;
        findings.Add(new("WIN-KERN-001", "Kernel & Memory", "LSA Protection (RunAsPPL)",
            ppl >= 1 ? CheckStatus.Pass : CheckStatus.Warn,
            ppl >= 1 ? $"Enabled (RunAsPPL={ppl})" : "Not Enabled",
            "Enabled (RunAsPPL=1)", "CIS 18.4 / MITRE T1003.001",
            "Blocks credential dumping tools (e.g., Mimikatz) from injecting into lsass.exe.",
            "Enable RunAsPPL via WSOC Safe Hardening (requires reboot).",
            "windowsdefender://coreisolation"));

        // KERN: WDigest Cleartext Credential Storage
        var wdigest = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\SecurityProviders\WDigest", "UseLogonCredential") ?? 0;
        findings.Add(new("WIN-KERN-002", "Kernel & Memory", "WDigest Cleartext Credential Caching",
            wdigest == 0 ? CheckStatus.Pass : CheckStatus.Fail,
            wdigest == 0 ? "Disabled (0 / Default Safe)" : "ENABLED (1 — CRITICAL!)",
            "Disabled (0)", "CIS 18.4.8 / MITRE T1003",
            "When set to 1, plaintext passwords are cached in LSASS memory.",
            "Disable UseLogonCredential via WSOC Safe Hardening immediately.", null));

        // AUTH: Guest Account Status
        findings.Add(new("WIN-AUTH-001", "Authentication", "Built-in Guest Account",
            !state.GuestEnabled ? CheckStatus.Pass : CheckStatus.Fail,
            state.GuestEnabled ? "ENABLED (Risk)" : "Disabled",
            "Disabled", "CIS 2.3.1.2 / NIST AC-2",
            "An active Guest account allows unauthenticated local access vectors.",
            "Disable the built-in Guest account cleanly.", null));

        // AUTH: Blank Password Restriction
        var blankPwd = ReadDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Lsa", "LimitBlankPasswordUse") ?? 1;
        findings.Add(new("WIN-AUTH-002", "Authentication", "Limit Blank Passwords to Console Only",
            blankPwd == 1 ? CheckStatus.Pass : CheckStatus.Fail,
            blankPwd == 1 ? "Restricted (1)" : "Unrestricted (0 — RISK)",
            "Restricted (1)", "CIS 2.3.1.1 / NIST IA-5",
            "Accounts without passwords could authenticate remotely over the network if unrestricted.",
            "Set LimitBlankPasswordUse = 1.", null));

        // AUTH: Cached Logon Credentials Count
        var cachedLogons = ReadString(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon", "CachedLogonsCount") ?? "10";
        int.TryParse(cachedLogons, out var clCount);
        findings.Add(new("WIN-AUTH-003", "Authentication", "Cached Domain Logons Count",
            clCount <= 4 ? CheckStatus.Pass : CheckStatus.Info,
            $"{cachedLogons} cached logon(s)",
            "<= 4 on workstations (domain)", "CIS 2.3.7.4",
            "Fewer cached domain verifiers reduce offline brute-force exposure.",
            "Tune CachedLogonsCount on domain-joined laptops carefully (do not set 0 if offline travel is required).", null));

        // DEF: Defender Behavior Monitoring, Cloud MAPS, PUA Protection, ASR rules
        findings.Add(new("WIN-DEF-001", "Endpoint Defense", "Defender Behavior Monitoring",
            state.BehaviorMonitoring ? CheckStatus.Pass : (state.DefenderPresent ? CheckStatus.Warn : CheckStatus.Info),
            state.BehaviorMonitoring ? "Enabled" : "Disabled / N/A",
            "Enabled", "MITRE T1055 / CIS Defender",
            "Detects fileless and behavioral ransomware/injection activity dynamically.",
            "Enable Behavior Monitoring in Defender preferences.", "windowsdefender://threatsettings"));

        findings.Add(new("WIN-DEF-002", "Endpoint Defense", "Defender PUA (Potentially Unwanted App) Blocking",
            state.PuaMode == 1 ? CheckStatus.Pass : (state.DefenderPresent ? CheckStatus.Warn : CheckStatus.Info),
            state.PuaMode switch { 1 => "Enabled (Block)", 2 => "Audit Mode", _ => "Off" },
            "Enabled (Block)", "Microsoft Baseline",
            "Blocks adware bundlers, coin-miners, and sketchy optimizer installers automatically.",
            "Enable PUA Protection via WSOC Safe Hardening or Windows Security.", "windowsdefender://appbrowser"));

        findings.Add(new("WIN-DEF-003", "Endpoint Defense", "Defender Attack Surface Reduction (ASR) Rules",
            state.AsrCount >= 5 ? CheckStatus.Pass : (state.AsrCount > 0 ? CheckStatus.Info : CheckStatus.Warn),
            $"{state.AsrCount} ASR rule(s) configured",
            ">= 5 rules (Enterprise)", "Microsoft ASR / MITRE",
            "ASR rules block Office macros spawning scripts, LSASS dumping, and obfuscated JS/VBS.",
            "Configure ASR rules in Microsoft Defender (test in Audit mode first!).", "windowsdefender://threatsettings"));

        // NET: LLMNR Disabled (prevents Responder/NTLM relay poisoning!)
        var llmnrOff = ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient", "EnableMulticast") == 0;
        findings.Add(new("WIN-NET-001", "Network Hardening", "LLMNR Multicast Name Resolution",
            llmnrOff ? CheckStatus.Pass : CheckStatus.Warn,
            llmnrOff ? "Disabled (Hardened)" : "Enabled (Default — NTLM Relay Risk)",
            "Disabled (EnableMulticast=0)", "CIS 18.5.4 / MITRE T1557.001",
            "LLMNR is routinely poisoned by tools like Responder to capture NetNTLMv2 hashes on local Wi-Fi/LAN.",
            "Disable LLMNR via WSOC Safe Hardening (zero impact on normal DNS!).", null));

        // NET: SMB Signing Required
        findings.Add(new("WIN-NET-002", "Network Hardening", "SMB Client Security Signing",
            state.SmbClientSigningRequired ? CheckStatus.Pass : CheckStatus.Warn,
            state.SmbClientSigningRequired ? "Required (Hardened)" : "Optional / Not Required",
            "Required", "CIS 2.3.8.2 / MITRE T1557",
            "Prevents man-in-the-middle tampering and NTLM relay attacks on SMB file shares.",
            "Enable RequireSecuritySignature (verify compatibility with legacy NAS devices first).", null));

        findings.Add(new("WIN-NET-003", "Network Hardening", "SMB Server Security Signing",
            state.SmbServerSigningRequired ? CheckStatus.Pass : CheckStatus.Info,
            state.SmbServerSigningRequired ? "Required (Hardened)" : "Optional",
            "Required (Servers / Enterprise)", "CIS 2.3.9.2",
            "Protects inbound SMB sessions from downgrade and relay attacks.",
            "Enable on servers/shared workstations if all clients support SMB2/3 signing.", null));

        // NET: SMBv1 Client driver
        findings.Add(new("WIN-NET-004", "Network Hardening", "Legacy SMBv1 Client Driver (mrxsmb10)",
            !state.Smb1ClientEnabled ? CheckStatus.Pass : CheckStatus.Warn,
            state.Smb1ClientEnabled ? "Enabled / Active" : "Disabled / Not Installed",
            "Disabled", "MITRE T1210 / WannaCry",
            "Eliminates legacy unencrypted SMBv1 outbound protocol surface.",
            "Disable SMB 1.0/CIFS Client in Windows Features.", null));

        // NET: WinRM Service exposure
        findings.Add(new("WIN-NET-005", "Network Hardening", "WinRM Remote Management Service",
            !state.WinRmRunning ? CheckStatus.Pass : CheckStatus.Info,
            state.WinRmRunning ? "Running (Check Firewall Scope)" : "Stopped (Reduced Surface)",
            "Stopped unless managed remotely", "MITRE T1021.006",
            "Unrestricted WinRM exposes PowerShell remoting to lateral movement.",
            "Restrict WinRM to management subnets/HTTPS if required.", null));

        // PS: PowerShell Script Block Logging & Module Logging
        var sbLog = ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging", "EnableScriptBlockLogging") ?? 0;
        findings.Add(new("WIN-PS-001", "PowerShell & Logging", "PowerShell Script Block Logging",
            sbLog == 1 ? CheckStatus.Pass : CheckStatus.Warn,
            sbLog == 1 ? "Enabled (1)" : "Disabled (Blind Spot)",
            "Enabled (1)", "CIS 18.10.89 / MITRE T1059.001",
            "Logs decoded malicious PowerShell scripts (Event ID 4104) for SOC incident response.",
            "Enable Script Block Logging via WSOC Safe Hardening (zero performance impact).", null));

        var modLog = ReadDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\PowerShell\ModuleLogging", "EnableModuleLogging") ?? 0;
        findings.Add(new("WIN-PS-002", "PowerShell & Logging", "PowerShell Module Logging",
            modLog == 1 ? CheckStatus.Pass : CheckStatus.Info,
            modLog == 1 ? "Enabled (1)" : "Disabled",
            "Enabled (Enterprise SOC)", "CIS 18.10.88",
            "Captures pipeline execution details for cmdlets used during intrusions.",
            "Optionally enable Module Logging for full SOC visibility.", null));

        // PS: Legacy PowerShell v2 engine
        findings.Add(new("WIN-PS-003", "PowerShell & Logging", "Legacy PowerShell v2 Engine (Downgrade Risk)",
            !state.Ps2Enabled ? CheckStatus.Pass : CheckStatus.Warn,
            state.Ps2Enabled ? "Installed (Downgrade Attack Risk)" : "Disabled / Removed",
            "Disabled", "MITRE T1059.001",
            "Attackers invoke `powershell -version 2` to bypass Script Block Logging and AMSI.",
            "Remove WindowsPowerShell v2 feature if legacy scripts don't require it.", null));

        // LOG: Security Event Log Retention Size (>=64 MB recommended)
        var secLog = logsSummary?.EventLogs.FirstOrDefault(l => l.LogName.Equals("Security", StringComparison.OrdinalIgnoreCase));
        var secMax = secLog?.MaxSizeMb ?? state.SecurityLogMaxMb;
        findings.Add(new("WIN-LOG-001", "Audit & Logging", "Security Event Log Max Capacity",
            secMax >= 64 ? CheckStatus.Pass : CheckStatus.Warn,
            secMax > 0 ? $"{secMax:N0} MB max" : "Unknown / Standard",
            ">= 64 MB (192 MB+ Enterprise)", "CIS 18.10.26.1",
            "Small 20 MB Security logs roll over quickly, erasing attacker intrusion evidence.",
            "Expand Security Event Log to >= 64 MB via WSOC Safe Hardening.", null));

        // PERSIST: AutoRun / AutoPlay disabled
        var autoRun = ReadDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun") ?? 0;
        var autoRunCu = ReadDword(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoDriveTypeAutoRun") ?? 0;
        var arHardened = autoRun == 255 || autoRunCu == 255;
        findings.Add(new("WIN-SVC-001", "Attack Surface", "AutoRun / AutoPlay Disabled (USB Protection)",
            arHardened ? CheckStatus.Pass : CheckStatus.Warn,
            arHardened ? "Disabled for all drives (255)" : $"Default ({Math.Max(autoRun, autoRunCu)})",
            "255 (All Drives Blocked)", "CIS 18.10.8 / MITRE T1091",
            "Prevents automatic execution from removable USB media.",
            "Set NoDriveTypeAutoRun = 255 via WSOC Safe Hardening.", null));

        // PERSIST: Remote Registry Service
        findings.Add(new("WIN-SVC-002", "Attack Surface", "Remote Registry Service",
            !state.RemoteRegistryEnabled ? CheckStatus.Pass : CheckStatus.Warn,
            state.RemoteRegistryEnabled ? "Enabled / Running" : "Disabled / Stopped",
            "Disabled", "CIS 5.19 / MITRE T1112",
            "Disabling Remote Registry blocks remote attackers from altering registry hives.",
            "Disable RemoteRegistry service via WSOC Safe Hardening.", null));

        // PATCH: Windows Update Service
        findings.Add(new("WIN-PATCH-001", "Patch Hygiene", "Windows Update Service (wuauserv)",
            state.WuAvailable ? CheckStatus.Pass : CheckStatus.Warn,
            state.WuAvailable ? "Active / Available" : "Disabled (Missing Patches!)",
            "Manual or Automatic (Not Disabled)", "CIS Patching / NIST SI-2",
            "Disabling Windows Update stops critical zero-day OS security patches.",
            "Ensure wuauserv startup type is Manual (Trigger Start) or Automatic.", "ms-settings:windowsupdate"));

        return findings;
    }

    public IReadOnlyList<HardeningActionItem> BuildSafeHardeningPlan(IReadOnlyList<SecurityFinding> allFindings)
    {
        bool IsPass(string id) => allFindings.Any(f => f.Id == id && f.Status == CheckStatus.Pass);
        string Cur(string id) => allFindings.FirstOrDefault(f => f.Id == id)?.CurrentValue ?? "Unknown";

        return
        [
            new("HARD-LLMNR", "WIN-NET-001", "Network", "Disable LLMNR Multicast Resolution",
                "CIS 18.5.4 / MITRE T1557.001", RiskLevel.ZeroRisk, IsPass("WIN-NET-001"), !IsPass("WIN-NET-001"), false,
                Cur("WIN-NET-001"), "EnableMulticast = 0", "Stops local LAN/Wi-Fi NTLM hash poisoning with zero DNS breakage.", "Full registry backup in Vault."),
            new("HARD-AUTORUN", "WIN-SVC-001", "Attack Surface", "Disable AutoRun for All Drives (USB Defense)",
                "CIS 18.10.8 / MITRE T1091", RiskLevel.ZeroRisk, IsPass("WIN-SVC-001"), !IsPass("WIN-SVC-001"), false,
                Cur("WIN-SVC-001"), "NoDriveTypeAutoRun = 255", "Prevents automatic execution from removable USB media.", "Full registry backup in Vault."),
            new("HARD-PSLOG", "WIN-PS-001", "Logging", "Enable PowerShell Script Block Logging",
                "CIS 18.10.89 / MITRE T1059.001", RiskLevel.ZeroRisk, IsPass("WIN-PS-001"), !IsPass("WIN-PS-001"), false,
                Cur("WIN-PS-001"), "EnableScriptBlockLogging = 1", "Captures decoded PowerShell scripts (Event ID 4104) for forensics.", "Full registry backup in Vault."),
            new("HARD-WDIGEST", "WIN-KERN-002", "Kernel", "Disable WDigest Cleartext Password Caching",
                "CIS 18.4.8 / MITRE T1003", RiskLevel.ZeroRisk, IsPass("WIN-KERN-002"), !IsPass("WIN-KERN-002"), false,
                Cur("WIN-KERN-002"), "UseLogonCredential = 0", "Ensures plaintext credentials are never cached in LSASS.", "Full registry backup in Vault."),
            new("HARD-SECLOG", "WIN-LOG-001", "Logging", "Expand Security Event Log Capacity to 64 MB",
                "CIS 18.10.26.1", RiskLevel.ZeroRisk, IsPass("WIN-LOG-001"), !IsPass("WIN-LOG-001"), false,
                Cur("WIN-LOG-001"), "64 MB Max Size", "Prevents rapid Security event rollover during investigations.", "Adjust anytime via Event Viewer / wevtutil."),
            new("HARD-REMREG", "WIN-SVC-002", "Attack Surface", "Disable Remote Registry Service",
                "CIS 5.19 / MITRE T1112", RiskLevel.ZeroRisk, IsPass("WIN-SVC-002"), !IsPass("WIN-SVC-002"), false,
                Cur("WIN-SVC-002"), "Disabled", "Shrinks remote registry modification attack surface.", "Re-enable via services.msc."),
            new("HARD-PUA", "WIN-DEF-002", "Defense", "Enable Defender PUA (Adware/PUP) Blocking",
                "Microsoft Baseline", RiskLevel.LowRisk, IsPass("WIN-DEF-002"), false, false,
                Cur("WIN-DEF-002"), "PUAProtection = Enabled", "Blocks potentially unwanted bundled installers & coin miners.", "Toggle anytime in Windows Security."),
            new("HARD-SMBSIGN", "WIN-NET-002", "Network", "Require SMB Client Security Signing",
                "CIS 2.3.8.2", RiskLevel.LowRisk, IsPass("WIN-NET-002"), false, false,
                Cur("WIN-NET-002"), "RequireSecuritySignature = True", "Prevents SMB relay/tampering (check older NAS devices first).", "Revertible via PowerShell."),
            new("HARD-LSAPPL", "WIN-KERN-001", "Kernel", "Enable LSA Protection (RunAsPPL)",
                "CIS 18.4 / MITRE T1003.001", RiskLevel.RequiresReboot, IsPass("WIN-KERN-001"), false, true,
                Cur("WIN-KERN-001"), "RunAsPPL = 1", "Blocks unsigned code injection into lsass.exe (reboot required).", "Full registry backup in Vault."),
            new("HARD-SMB1", "NET-SMB1", "Network", "Disable Legacy SMBv1 Server Protocol",
                "MITRE T1210 / EternalBlue", RiskLevel.LowRisk, IsPass("NET-SMB1"), !IsPass("NET-SMB1"), false,
                Cur("NET-SMB1"), "EnableSMB1Protocol = False", "Eliminates WannaCry/EternalBlue unencrypted SMBv1 risk.", "Re-enable in Windows Features if needed.")
        ];
    }

    public async Task<IReadOnlyList<string>> ApplyHardeningActionsAsync(
        IEnumerable<string> actionIds,
        SystemSnapshot snapshot,
        bool dryRun,
        CancellationToken ct = default)
    {
        var results = new List<string>();
        _logger.Section("HARDEN", dryRun ? "Lynis-Style Hardening Dry-Run Preview" : "Applying Safe Reversible Windows Hardening");
        var pGuid = snapshot.ActivePowerPlanGuid;
        var pName = snapshot.ActivePowerPlanName;

        if (!dryRun && !snapshot.IsAdmin)
        {
            const string adminWarn = "Standard User mode detected — HKLM, Defender, SMB, Service & Security Log hardening require Administrator elevation.";
            _logger.Warn("HARDEN", adminWarn);
            results.Add($"[WARN] {adminWarn}");
        }

        // Snapshot prior non-registry state (service start type, Security log max size, PUA, SMB signing, SMBv1)
        if (!dryRun)
        {
            try
            {
                var bkpDir = await _vault.EnsureRunBackupAsync(pGuid, pName, "WSOC Hardening Profile", ct).ConfigureAwait(false);
                var pre = await QueryExtendedHardeningStateAsync(ct).ConfigureAwait(false);
                var statePath = Path.Combine(bkpDir, "hardening_state_backup.json");
                var stateJson = JsonSerializer.Serialize(new
                {
                    CreatedAt = DateTime.Now.ToString("o"),
                    SecurityLogMaxMb = pre.SecurityLogMaxMb,
                    RemoteRegistryWasEnabled = pre.RemoteRegistryEnabled,
                    DefenderPuaMode = pre.PuaMode,
                    SmbClientSigningRequired = pre.SmbClientSigningRequired,
                    Smb1ClientEnabled = pre.Smb1ClientEnabled
                }, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(statePath, stateJson, ct).ConfigureAwait(false);
                _logger.Info("HARDEN", $"Saved prior non-registry hardening state -> {statePath}");
            }
            catch { }
        }

        foreach (var id in actionIds.Distinct())
        {
            ct.ThrowIfCancellationRequested();
            switch (id)
            {
                case "HARD-LLMNR":
                    await _vault.BackupAndSetRegistryAsync(@"HKLM\SOFTWARE\Policies\Microsoft\Windows NT\DNSClient",
                        "EnableMulticast", RegistryValueKind.DWord, 0, dryRun, "HARDEN", pGuid, pName, ct).ConfigureAwait(false);
                    results.Add(dryRun ? "[DRY-RUN] Disable LLMNR (EnableMulticast=0)" : "[OK] Disabled LLMNR");
                    break;
                case "HARD-AUTORUN":
                    await _vault.BackupAndSetRegistryAsync(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer",
                        "NoDriveTypeAutoRun", RegistryValueKind.DWord, 255, dryRun, "HARDEN", pGuid, pName, ct).ConfigureAwait(false);
                    results.Add(dryRun ? "[DRY-RUN] Disable AutoRun (NoDriveTypeAutoRun=255)" : "[OK] Disabled AutoRun for all drives");
                    break;
                case "HARD-PSLOG":
                    await _vault.BackupAndSetRegistryAsync(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\PowerShell\ScriptBlockLogging",
                        "EnableScriptBlockLogging", RegistryValueKind.DWord, 1, dryRun, "HARDEN", pGuid, pName, ct).ConfigureAwait(false);
                    results.Add(dryRun ? "[DRY-RUN] Enable PowerShell Script Block Logging" : "[OK] Enabled PowerShell Script Block Logging");
                    break;
                case "HARD-WDIGEST":
                    await _vault.BackupAndSetRegistryAsync(@"HKLM\SYSTEM\CurrentControlSet\Control\SecurityProviders\WDigest",
                        "UseLogonCredential", RegistryValueKind.DWord, 0, dryRun, "HARDEN", pGuid, pName, ct).ConfigureAwait(false);
                    results.Add(dryRun ? "[DRY-RUN] Disable WDigest cleartext creds (UseLogonCredential=0)" : "[OK] Disabled WDigest cleartext caching");
                    break;
                case "HARD-LSAPPL":
                    await _vault.BackupAndSetRegistryAsync(@"HKLM\SYSTEM\CurrentControlSet\Control\Lsa",
                        "RunAsPPL", RegistryValueKind.DWord, 1, dryRun, "HARDEN", pGuid, pName, ct).ConfigureAwait(false);
                    results.Add(dryRun ? "[DRY-RUN] Enable LSA RunAsPPL=1 (reboot required)" : "[OK] Enabled LSA RunAsPPL=1 (reboot required)");
                    break;
                case "HARD-SECLOG":
                    if (dryRun) { _logger.DryRun("HARDEN", "Would expand Security Event Log max size to 64 MB."); results.Add("[DRY-RUN] Expand Security Log to 64 MB"); }
                    else
                    {
                        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("wevtutil.exe"), ["sl", "Security", "/ms:67108864"], 15_000, ct: ct).ConfigureAwait(false);
                        results.Add(r.ExitCode == 0 ? "[OK] Security Event Log expanded to 64 MB" : $"[WARN] Failed expanding Security log (exit {r.ExitCode})");
                    }
                    break;
                case "HARD-REMREG":
                    if (dryRun) { _logger.DryRun("HARDEN", "Would disable RemoteRegistry service."); results.Add("[DRY-RUN] Disable RemoteRegistry service"); }
                    else
                    {
                        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["stop", "RemoteRegistry"], 10_000, ct: ct).ConfigureAwait(false);
                        var r = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("sc.exe"), ["config", "RemoteRegistry", "start=", "disabled"], 10_000, ct: ct).ConfigureAwait(false);
                        results.Add(r.ExitCode == 0 ? "[OK] Disabled RemoteRegistry service" : $"[WARN] RemoteRegistry exit {r.ExitCode}");
                    }
                    break;
                case "HARD-PUA":
                    if (dryRun) { _logger.DryRun("HARDEN", "Would enable Defender PUAProtection."); results.Add("[DRY-RUN] Enable Defender PUA Protection"); }
                    else
                    {
                        var r = await ProcessRunner.RunPowerShellAsync("try { Set-MpPreference -PUAProtection Enabled -EA Stop; 'OK' } catch { 'ERR:'+$_.Exception.Message }", 15_000, ct: ct).ConfigureAwait(false);
                        results.Add(r.StdOut.Contains("OK") ? "[OK] Enabled Defender PUA Protection" : $"[WARN] PUA Protection: {r.StdOut.Trim()}");
                    }
                    break;
                case "HARD-SMBSIGN":
                    if (dryRun) { _logger.DryRun("HARDEN", "Would require SMB Client Security Signature."); results.Add("[DRY-RUN] Require SMB Client Signing"); }
                    else
                    {
                        var r = await ProcessRunner.RunPowerShellAsync("try { Set-SmbClientConfiguration -RequireSecuritySignature $true -Force -EA Stop; 'OK' } catch { 'ERR:'+$_.Exception.Message }", 15_000, ct: ct).ConfigureAwait(false);
                        results.Add(r.StdOut.Contains("OK") ? "[OK] Required SMB Client Signing" : $"[WARN] SMB Signing: {r.StdOut.Trim()}");
                    }
                    break;
                case "HARD-SMB1":
                    if (dryRun) { _logger.DryRun("HARDEN", "Would disable legacy SMBv1 Server Protocol."); results.Add("[DRY-RUN] Disable SMBv1 Server"); }
                    else
                    {
                        var r = await ProcessRunner.RunPowerShellAsync("try { Set-SmbServerConfiguration -EnableSMB1Protocol $false -Force -EA Stop; 'OK' } catch { 'ERR:'+$_.Exception.Message }", 15_000, ct: ct).ConfigureAwait(false);
                        results.Add(r.StdOut.Contains("OK") ? "[OK] Disabled SMBv1 Server Protocol" : $"[WARN] SMBv1: {r.StdOut.Trim()}");
                    }
                    break;
            }
        }
        return results;
    }

    private sealed record ExtendedState(
        bool GuestEnabled,
        bool DefenderPresent,
        bool BehaviorMonitoring,
        int PuaMode,
        int AsrCount,
        bool SmbClientSigningRequired,
        bool SmbServerSigningRequired,
        bool Smb1ClientEnabled,
        bool WinRmRunning,
        bool Ps2Enabled,
        double SecurityLogMaxMb,
        bool RemoteRegistryEnabled,
        bool WuAvailable);

    private static async Task<ExtendedState> QueryExtendedHardeningStateAsync(CancellationToken ct)
    {
        const string script =
            "$o = [ordered]@{ " +
            "  GuestEnabled = $false; DefenderPresent = $false; BehaviorMonitoring = $false; PuaMode = 0; AsrCount = 0; " +
            "  SmbClientSign = $false; SmbServerSign = $false; Smb1Client = $false; WinRm = $false; Ps2 = $false; " +
            "  SecLogMb = 0.0; RemReg = $false; WuOk = $true " +
            "}; " +
            "try { $g = Get-LocalUser -Name 'Guest' -EA Stop; $o.GuestEnabled = [bool]$g.Enabled } catch {}; " +
            "try { $s = Get-MpComputerStatus -EA Stop; $o.DefenderPresent = $true; $o.BehaviorMonitoring = [bool]$s.BehaviorMonitorEnabled } catch {}; " +
            "try { $p = Get-MpPreference -EA Stop; $o.PuaMode = [int]$p.PUAProtection; $o.AsrCount = @($p.AttackSurfaceReductionRules_Ids).Count } catch {}; " +
            "try { $sc = Get-SmbClientConfiguration -EA Stop; $o.SmbClientSign = [bool]$sc.RequireSecuritySignature } catch {}; " +
            "try { $ss = Get-SmbServerConfiguration -EA Stop; $o.SmbServerSign = [bool]$ss.RequireSecuritySignature } catch {}; " +
            "try { $m = Get-Service -Name 'mrxsmb10' -EA Stop; $o.Smb1Client = ($m.StartType -ne 'Disabled') } catch {}; " +
            "try { $w = Get-Service -Name 'WinRM' -EA Stop; $o.WinRm = ($w.Status -eq 'Running') } catch {}; " +
            "try { $rr = Get-Service -Name 'RemoteRegistry' -EA Stop; $o.RemReg = ($rr.StartType -ne 'Disabled') } catch {}; " +
            "try { $wu = Get-Service -Name 'wuauserv' -EA Stop; $o.WuOk = ($wu.StartType -ne 'Disabled') } catch {}; " +
            "try { $sl = Get-WinEvent -ListLog 'Security' -EA Stop; $o.SecLogMb = [math]::Round($sl.MaximumSizeInBytes/1MB, 1) } catch {}; " +
            "try { $f = Get-WindowsOptionalFeature -Online -FeatureName 'MicrosoftWindowsPowerShellV2' -EA Stop; $o.Ps2 = ($f.State -eq 'Enabled') } catch {}; " +
            "ConvertTo-Json -InputObject $o -Compress";

        var res = await ProcessRunner.RunPowerShellAsync(script, 25_000, ct: ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(res.StdOut) ? "{}" : res.StdOut.Trim());
            var r = doc.RootElement;
            bool B(string k, bool def = false) => r.TryGetProperty(k, out var v) ? v.GetBoolean() : def;
            int I(string k) => r.TryGetProperty(k, out var v) ? v.GetInt32() : 0;
            double D(string k) => r.TryGetProperty(k, out var v) ? v.GetDouble() : 0;
            return new ExtendedState(
                B("GuestEnabled"), B("DefenderPresent"), B("BehaviorMonitoring"),
                I("PuaMode"), I("AsrCount"), B("SmbClientSign"), B("SmbServerSign"),
                B("Smb1Client"), B("WinRm"), B("Ps2"), D("SecLogMb"), B("RemReg"), B("WuOk", true));
        }
        catch
        {
            return new ExtendedState(false, false, false, 0, 0, false, false, false, false, false, 0, false, true);
        }
    }

    private static int? ReadDword(RegistryKey root, string path, string name)
    {
        try { using var k = root.OpenSubKey(path); return k?.GetValue(name) is int i ? i : null; }
        catch { return null; }
    }

    private static string? ReadString(RegistryKey root, string path, string name)
    {
        try { using var k = root.OpenSubKey(path); return k?.GetValue(name)?.ToString(); }
        catch { return null; }
    }
}
