<div align="center">

<img src="assets/wsoc-hero.svg" alt="WSOC v3.0 Enterprise — Junk Cleaner, Windows Logs Manager, Gaming Ready & Lynis-Style Security Hardening" width="100%" />

<br/>

[![Edition](https://img.shields.io/badge/Edition-v3.0%20Enterprise%20Native%20EXE-00B4FF?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011%20(24H2%2F26H2)-0078D4?style=for-the-badge&logo=windows&logoColor=white)](#quick-start)
[![Gaming](https://img.shields.io/badge/Gaming%20Ready-Safe%20%26%20Revertible-10B981?style=for-the-badge)](#gaming-ready-command-center)
[![Security](https://img.shields.io/badge/Security%20Audit-Lynis--Style%20SOC-F59E0B?style=for-the-badge)](#security-auditing--hardening-lynis-for-windows)
[![Tests](https://img.shields.io/badge/Tests-88%2F88%20Passing-34D399?style=for-the-badge)](#build--test-from-source)
[![License](https://img.shields.io/badge/License-MIT-3B82F6?style=for-the-badge)](./LICENSE)

<p>
  <a href="https://www.wsoctool.com/"><strong>Official Website</strong></a> &bull;
  <a href="#live-enterprise-gui-screenshots">Screenshots</a> &bull;
  <a href="#why-wsoc-beats-every-competitor">Comparison</a> &bull;
  <a href="#security-auditing--hardening-lynis-for-windows">SOC Hardening</a> &bull;
  <a href="#windows-logs-manager">Logs Manager</a> &bull;
  <a href="#checksum-verification-sha-256">SHA-256</a>
</p>

</div>

<div align="center">
  <a href="https://www.wsoctool.com/" target="_blank" rel="noopener noreferrer">
    <img src="assets/wsoc-download-cta.svg" alt="Download WSOC v3.0 Enterprise EXE" width="560" />
  </a>
</div>

---

# WSOC Enterprise v3.0 — All-in-One Windows Optimizer, Logs Manager & Security Command Center

**WSOC Enterprise v3.0 is a 100% native, zero-telemetry Windows 10 & 11 desktop application (`WSOC.exe`, built on .NET 10 WPF with zero third-party NuGet dependencies and zero external batch scripts).**

Built to replace scattered cleaners, tweakers, log viewers, and security scanners with one cohesive enterprise command center:
1. **Whole-System & Deep All-Drives Scan Dashboard** — single prominent **Scan Whole System** button plus **Deep Scan ALL Drives & Apps** (uncapped recursive log & junk discovery across every ready fixed drive, results rendered directly on the dashboard).
2. **RAM Cleaner (`RAM-01`..`RAM-07`)** — placed directly before Junk Cleaner! Native Win32 / NT kernel memory optimizer (`GlobalMemoryStatusEx`, `GetPerformanceInfo`, `EmptyWorkingSet`, `NtSetSystemInformation` classes `80` & `130` — same kernel primitives as Sysinternals `RAMMap`), foreground game/app protection, protected OS/Defender/anti-cheat process guards, top memory consumers inspector with selective trim, and opt-in threshold auto-clean (OFF by default).
3. **Junk Cleaner (`CLN-01`..`CLN-13`)** — ACL-safe cleanup preserving NTFS permissions, `Downloads`, cookies, passwords, and active GPU shaders, plus Deep All-Drives Junk Discovery.
4. **Performance Engine (`OPT-01`..`OPT-13`)** — hardware-aware SSD TRIM (`defrag /C /O /H`), NTFS `fsutil`, Desktop/Laptop power plans, TCP `autotuninglevel=normal` & RSS, timer hygiene, and balanced visuals.
5. **Windows Logs Manager** — inspect **every Windows Event Log channel** (virtualized, zero cap) with live **Enabled/Disabled pill toggle switches** (`wevtutil sl` with critical-log & Classic clear-only guards), bulk **Clean All Logs** / **Disable All Logs** / **Re-enable Saved Logs**, CSV export, plus an **All Drives & App Logs** scanner & safe cleaner.
6. **Gaming Ready Command Center** — safe revertible Game Mode, GameDVR off, optional HAGS, Windowed Game Optimizations, VRR, Win32 refresh-rate check, Anti-Cheat preflight (TPM 2.0 / Secure Boot / UEFI / HVCI), Runtime verification & shader protection.
7. **Driver Center** — `Win32_PnPSignedDriver` + `Win32_PnPEntity` error-code inventory, Windows Update WHQL scan, `pnputil` backup export, and verified NVIDIA/AMD/Intel HTTPS portals.
8. **Lynis-Style Security Auditing & Hardening (SOC)** — 30+ real CIS/NIST/MITRE controls, Hardening Index (0–100 + grade), listening TCP ports & Startup Authenticode signatures, and a backup-snapshotted **One-Click Safe Hardening Profile**.
9. **Network Toolkit, Deep Repair Vault, Realistic Rocket Cursor & Synthesized UI Sound Effects** — ICMP latency/jitter/loss + uncached UDP DNS benchmarks, streaming `DISM`/`SFC`/`CHKDSK`, 1-click rollback vault, custom metallic rocket cursor (`wsoc-rocket.cur` + boost hover variant), and subtle harmonic audio cues (both toggleable from the top bar).

---

## 5-Pillar Architecture Pipeline

<div align="center">
  <img src="assets/wsoc-architecture.svg" alt="WSOC v3.0 Enterprise 5-Pillar Native Windows Suite" width="100%" />
</div>

---

## Live Enterprise GUI Screenshots

*Real screenshots captured directly from the running `WSOC.exe` v3.0 application on Windows 11 26H2.*

| Command Dashboard (`SCAN WHOLE SYSTEM` & Deep All-Drives Results) | RAM Cleaner (`RAM-01..RAM-07`, Win32 / NT Kernel) |
| :---: | :---: |
| <img src="assets/screenshots/wsoc-ui-dashboard.png" alt="WSOC v3.0 Command Dashboard screenshot" width="100%"/> | <img src="assets/screenshots/wsoc-ui-ramcleaner.png" alt="WSOC v3.0 RAM Cleaner screenshot" width="100%"/> |

| Windows Logs Manager (492 Event Logs + Toggle Switches) | Security Auditing & Hardening (Lynis-Style SOC Engine) |
| :---: | :---: |
| <img src="assets/screenshots/wsoc-ui-logs.png" alt="WSOC v3.0 Windows Logs Manager screenshot" width="100%"/> | <img src="assets/screenshots/wsoc-ui-security.png" alt="WSOC v3.0 Lynis-style Security Auditing & Hardening screenshot" width="100%"/> |

| Junk Cleaner (`CLN-01..CLN-13`, ACL-Safe) | Gaming Ready Command Center |
| :---: | :---: |
| <img src="assets/screenshots/wsoc-ui-cleaner.png" alt="WSOC v3.0 Junk Cleaner screenshot" width="100%"/> | <img src="assets/screenshots/wsoc-ui-gaming.png" alt="WSOC v3.0 Gaming Ready Command Center screenshot" width="100%"/> |

| Driver Center & Official Vendor Portals |
| :---: |
| <img src="assets/screenshots/wsoc-ui-drivers.png" alt="WSOC v3.0 Driver Center screenshot" width="62%"/> |

---

## Why WSOC Beats Every Competitor

| Capability | **WSOC v3.0 Enterprise** | Chris Titus WinUtil | Wintoys | Hellzerg Optimizer | BleachBit | CCleaner Free |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **100% Native GUI + Headless CLI** | **Yes (`WSOC.exe`)** | PowerShell script | Store App (no CLI) | Portable GUI | GUI + CLI | Installer GUI |
| **Whole-System Bottleneck & Log Scanner** | **Yes (Parallel)** | No | No | No | No | Limited |
| **Windows Event Logs Enable/Disable Manager** | **Yes (Toggle UI)** | No | No | No | No | No |
| **Lynis-Style Security Audit + Safe Hardening** | **Yes (30+ Controls)** | No | No | No | No | No |
| **Gaming Ready (Hz, Anti-Cheat, HAGS, VRR)** | **Yes (All-in-One)** | Partial | Partial | Partial | No | No |
| **Official Driver Audit + WHQL + Backup** | **Yes (`pnputil` + WUA)** | Apps only | No | No | No | Paid upsell |
| **Latency/Jitter + Uncached DNS Bench** | **Yes** | No | No | No | No | No |
| **Dry-Run + 1-Click Rollback + SHA-256 Reports** | **Yes (HTML/JSON/CSV)** | Partial | Instant toggles | Limited | Preview only | Limited |
| **Zero Telemetry & Zero 3rd-Party NuGet Deps** | **Yes (MIT)** | Yes | Closed source | Yes | Yes | Closed / ads |

---

## RAM Cleaner (100% Native Win32 / NT Kernel)

Located directly before **Junk Cleaner**, WSOC's **RAM Cleaner** uses the exact same Windows Memory Manager APIs as Microsoft Sysinternals `RAMMap` — zero fake memory-filling loops, zero silent process killing, and zero disabling of Windows Memory Compression or Pagefile:
- **`RAM-01`** — Trim Idle Process Working Sets (`EmptyWorkingSet`, protects System/Defender/DWM/anti-cheat/WSOC & active foreground app/game)
- **`RAM-02`** — Purge Low-Priority Standby List (`NtSetSystemInformation` class `80`, cmd `5` — default ON, zero stutter)
- **`RAM-03`** — Combine Identical Physical Pages (native class `130` deduplication, zero disk writes)
- **`RAM-04`** — Flush Modified Page List (`class 80`, cmd `3`)
- **`RAM-05`** — Compact WSOC Managed Heap & Working Set (`GC` LOH compaction)
- **`RAM-06`** — *Opt-in:* Purge Full Standby File Cache (`class 80`, cmd `4` — pre-game / VM / local AI)
- **`RAM-07`** — *Opt-in:* System-Wide Empty Working Sets (`class 80`, cmd `2`, RAMMap-style)
- Includes live **Physical Used / Available / Standby Cache / Commit Charge / Kernel Paged & Non-Paged Pools**, a **Top Memory Consumers** inspector with selective safe trim, and an **opt-in auto-clean threshold** (OFF by default, LIVE mode only).

---

## Security Auditing & Hardening ("Lynis for Windows")

Inspired by **Lynis** on Linux, WSOC runs **30+ Windows-native security checks** across 9 categories (`BOOT`, `DEF`, `KERN`, `AUTH`, `NET`, `PS`, `LOG`, `PERSIST`, `PATCH`) mapped to **CIS Benchmarks**, **NIST 800-53**, **MITRE ATT&CK**, and **Microsoft Security Baselines**. It computes a **Hardening Index (0–100 + Grade)** and provides a backup-snapshotted **One-Click Safe Hardening Profile**:
- Disable LLMNR multicast name resolution (`EnableMulticast = 0`)
- Disable USB AutoRun for all drives (`NoDriveTypeAutoRun = 255`)
- Enable PowerShell Script Block Logging (`Event ID 4104`)
- Disable WDigest cleartext credential caching (`UseLogonCredential = 0`)
- Expand Security Event Log capacity to `>= 64 MB`
- Disable Remote Registry service
- Optional: Defender PUA Blocking, SMB Client Signing, LSA Protection (`RunAsPPL = 1`, reboot required), and legacy SMBv1 removal

---

## Windows Logs Manager

- **Single-Click Enterprise DFIR / SOC Logging Toggle** — turn ON/OFF full ransomware & threat-hunting telemetry with automatic JSON + `auditpol` rollback snapshot: **37 critical DFIR channels** (`1 GB`/`512 MB`/`256 MB`, or SSD-safe Compact `128/64/32 MB`), optional **auto-enable Operational/Admin channels** (skipping `Debug`/`Trace`), **27 Advanced Audit Policies**, **Process Command-Line logging**, **PowerShell ScriptBlock/Module/Transcription** (ACL-locked `C:\PS_Transcripts` restricted to `SYSTEM` + `Administrators`), **Defender hardening & 4 ASR rules**, **Firewall allowed/dropped logging**, **AppIDSvc**, **SMB auditing**, **RDP logging**, **WEF (`Wecsvc`)**, optional **Microsoft-signed `Sysmon64`**, and safe **Circular** default (retention `/rt:true` opt-in). Core logs & Defender Real-Time Monitoring stay protected on turn-off.
- Enumerates **every Windows Event Log channel** (`Get-WinEvent -ListLog *`, virtualized zero cap) with live search, filters (`Enabled`, `All`, `Disabled`, `Oversized >=10 MB`, `Core Windows`, `Classic (Clear-Only)`, `Third-Party`), pill **Enabled/Disabled toggle switches** (`wevtutil sl`), bulk **Clean All Logs** / **Disable All Logs** / **Re-enable Saved Logs**, and CSV export.
- Scans **all drives & installed software log files** (`.log`, `.etl`, `.evtx`, `.dmp`, `.wer`, rotated `.log.1`, etc.) with safe unlocked cleanup.

---

## Quick Start & Headless CLI

1. Download `WSOC-v3.0.0-Enterprise-win-x64.zip` from [Releases](https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner/releases/latest) (framework-dependent build requires [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0); GitHub Actions publishes the standalone self-contained single-file `WSOC.exe`).
2. Extract and run `WSOC.exe` — launches in **DRY-RUN SAFE** mode with **zero UAC prompt**, realistic rocket cursor, and subtle startup sound (both toggleable in the top bar).
3. Click **`SCAN WHOLE SYSTEM`** on the Command Dashboard for an immediate full diagnostic!

```powershell
# Headless Whole-System Scan + standalone SHA-256 HTML report
WSOC.exe --scan --dryrun --silent --report html --output C:\Reports\wsoc-scan.html

# RAM Cleaner / Junk Cleaner / Performance Engine / Logs / Deep All-Drives Scan / Gaming / SOC Audit
WSOC.exe --ram --dryrun
WSOC.exe --clean --dryrun
WSOC.exe --optimize --dryrun
WSOC.exe --logs
WSOC.exe --enterprise-logs-on --dryrun
WSOC.exe --enterprise-logs-off --dryrun
WSOC.exe --deepscan --dryrun
WSOC.exe --gaming --dryrun
WSOC.exe --audit --report json --output C:\Reports\soc-audit.json
WSOC.exe --net
WSOC.exe --restore --dryrun
```

---

## Build & Test From Source

```powershell
git clone https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner.git
cd windows-speed-optimizer-junk-cleaner
dotnet build WSOC.sln -c Release
dotnet run --project tests/WSOC.Tests/WSOC.Tests.csproj -c Release
```

**88/88 automated tests passing** with **0 Warnings, 0 Errors**.

---

## Checksum Verification (SHA-256)

```powershell
Get-FileHash ".\WSOC-v3.0.0-Enterprise-win-x64.zip" -Algorithm SHA256
```

| Artifact | SHA-256 Digest |
| :--- | :--- |
| `WSOC.exe` (v3.0.0 apphost) | `A15DC121C772793D4757EA2EBDF96826A21FDC57EEA6C73C8B37C4B0923E7211` |
| `WSOC.dll` (v3.0.0 UI assembly) | `7A850D7FF7DE9667432E01CAADB0DEE4B5CC88D2FC36D26413AC65C88AD56DF4` |
| `WSOC.Core.dll` (v3.0.0 core engine) | `DBEAEA5C9791E75C5C5E5EDA0DB8B10CB42B7EAE56FEC53D4BB9C43B7D3B8D55` |
| `WSOC-v3.0.0-Enterprise-win-x64.zip` | `417609F38628F5B7CE673A0FB2143BB47D770E671384DB1460A343EC8C19CC65` |

See [SHA256SUMS.txt](./SHA256SUMS.txt) &bull; [SECURITY.md](./SECURITY.md) &bull; [CHANGELOG.md](./CHANGELOG.md) &bull; [LICENSE](./LICENSE) (MIT)
