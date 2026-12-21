<div align="center">

<img src="assets/wsoc-hero.svg" alt="WSOC - Windows Speed Optimizer and Junk Cleaner Animated Banner" width="100%" />

<br/>

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%7C%20Windows%2011-0078D4?style=for-the-badge&logo=windows&logoColor=white)](./WSOC%20-%20Windows%20Speed%20Optimizer%20%26%20Junk%20Cleaner.bat)
[![Strategies](https://img.shields.io/badge/Strategies-26%20A--Z%20Modules-10B981?style=for-the-badge)](#complete-a-z-strategy-map)
[![Safety](https://img.shields.io/badge/Safety-Dry--Run%20%26%20Full%20Revert-38BDF8?style=for-the-badge)](#safety-dry-run--rollback-architecture)
[![Engine](https://img.shields.io/badge/Built%20With-Batch%20%2B%20PowerShell-1E293B?style=for-the-badge&logo=powershell&logoColor=38BDF8)](#quick-start)
[![Dependencies](https://img.shields.io/badge/Dependencies-Zero%20Third--Party%20Tools-0F172A?style=for-the-badge)](#why-wsoc-vs-generic-batch-cleaners)
[![License](https://img.shields.io/badge/License-MIT-3B82F6?style=for-the-badge)](./LICENSE)

<p>
  <a href="https://www.wsoctool.com/"><strong>Live Website</strong></a> &bull;
  <a href="#why-wsoc-vs-generic-batch-cleaners">Why WSOC</a> &bull;
  <a href="#live-terminal-preview">Preview</a> &bull;
  <a href="#complete-a-z-strategy-map">A-Z Strategies</a> &bull;
  <a href="#quick-start">Quick Start</a> &bull;
  <a href="#command-line-options">CLI Reference</a> &bull;
  <a href="#frequently-asked-questions">FAQ</a>
</p>

</div>

<br/>

<div align="center">
  <a href="https://www.wsoctool.com/" target="_blank" rel="noopener noreferrer">
    <img src="assets/wsoc-download-cta.svg" alt="Download WSOC v2.0 and Visit Official Website" width="560" />
  </a>
</div>

---

# WSOC — Windows Speed Optimizer & Junk Cleaner (A–Z Edition)

**WSOC (`WSOC - Windows Speed Optimizer & Junk Cleaner.bat`) is a free, open-source Windows 11 and Windows 10 speed optimizer, PC performance booster, and A–Z junk cleaner written in pure Batch + PowerShell with zero third-party executables.**

Unlike legacy `.bat` tweakers that break NTFS permissions, wipe active `Prefetch` or browser logins, disable TCP auto-tuning, or fail on modern Windows 11 builds (`wmic`-free for 24H2+), WSOC uses **26 verified A–Z Windows maintenance strategies** backed by native Windows tools (`Dism.exe`, `Defrag.exe`, `cleanmgr.exe`, `fsutil.exe`, `powercfg.exe`, `Clear-RecycleBin`, and `Delete-DeliveryOptimizationCache`) with a **Dry-Run preview mode**, **System Restore Point integration**, and **1-click registry/power/fsutil rollback**.

---

## 4-Stage Optimization & Safety Pipeline

<div align="center">
  <img src="assets/wsoc-architecture.svg" alt="WSOC Animated 4-Stage Windows Optimization and Cleanup Pipeline" width="100%" />
</div>

---

## Live Terminal Preview

<div align="center">
  <img src="assets/wsoc-terminal-demo.svg" alt="Animated Windows Terminal preview of WSOC Dry-Run and A-Z optimization" width="100%" />
</div>

*Illustrative preview of `/ALL /DRYRUN /SILENT` scanning system caches, guarding pending Windows Updates, and logging every action before making changes.*

---

## Why WSOC vs. Generic Batch Cleaners

Many "Windows Speed Booster" scripts copy outdated myths that slow down Windows or damage system stability. WSOC enforces engineering-grade safeguards:

| Area | Common Generic `.bat` Mistake | WSOC 100% Correct Windows Strategy |
| :--- | :--- | :--- |
| **Temp Folders** | `rd /s /q C:\Windows\Temp` + `md` (destroys NTFS ACLs) | Deletes only contents inside `Temp` (`1h+` age filter), keeps root folders & ACLs intact |
| **Reparse Points** | Blind recursive deletes that can traverse NTFS junctions | Explicitly skips `ReparsePoint` junctions/symlinks and refuses protected OS/user roots |
| **Prefetch** | Wipes all of `C:\Windows\Prefetch` (slows boot & app launch) | Keeps `layout.ini`, `ReadyBoot`, and active `.pf` files; prunes only `30+ day` stale `.pf` files |
| **Windows Update** | Deletes entire `SoftwareDistribution` (loses update history) | Checks pending reboot flags first; cleans only `Download` & restores `wuauserv`/`bits` state |
| **Disk Cleanup** | Calls `cleanmgr /sagerun:1` unconfigured (or wipes `Downloads`) | Configures `StateFlags0100` safely and explicitly forces `DownloadsFolder = 0` |
| **Recycle Bin** | `rd /s /q C:\$Recycle.Bin` (C: drive only, breaks SID folders) | Runs `Clear-RecycleBin -Force` via the Windows Shell API across all fixed drives |
| **Drive Optimization** | Hardcodes `defrag C: /O` & `D: /O` | Runs `defrag.exe /C /O /H` (auto TRIM on SSD/NVMe, defrag on HDD across all volumes) |
| **Network Tuning** | Sets `autotuninglevel=disabled` (throttles broadband speeds) | Verifies `autotuninglevel=normal`, `rss=enabled`, and flushes DNS/ARP/NetBIOS caches |
| **Laptop vs. Desktop** | Forces Ultimate Performance & disables Hibernate on laptops | Detects battery status (`SystemInformation.PowerStatus`); protects laptop battery & hibernate |
| **Windows 11 24H2+** | Relies on `wmic` (deprecated and removed in Windows 11 24H2+) | Zero `wmic` dependency — uses .NET, PowerShell storage/OS APIs, and `System32` tools |
| **Reversibility** | No backup or undo path | Saves exact pre-edit registry values, power plan GUID, & `fsutil` state for `/RESTORE` |

---

## Complete A–Z Strategy Map

### Part 1: `[A–M]` Deep Junk & Cache Cleaner

| ID | Strategy | Exact Target & Safety Guard |
| :---: | :--- | :--- |
| **A** | **Active Temp Files (ACL-Safe)** | Cleans unlocked files `1h+` old inside `%SystemRoot%\Temp`, `%TEMP%`, `%LOCALAPPDATA%\Temp`, and `Downloaded Program Files` while preserving directory ACLs. |
| **B** | **Browser Disposable Caches** | Clears `Cache`, `Code Cache`, `GPUCache`, `GrShaderCache`, `Dawn*Cache`, and `cache2` for Edge, Chrome, Brave, Vivaldi, Opera/GX, and Firefox. **Never deletes cookies, passwords, history, or bookmarks.** |
| **C** | **Crash Dumps & WER Reports** | Clears `%SystemRoot%\Minidump`, `MEMORY.DMP`, `LiveKernelReports\*.dmp`, `CrashDumps`, and Windows Error Reporting (`WER`) `ReportArchive`/`ReportQueue`/`Temp`. |
| **D** | **Delivery Optimization & WU Cache** | Checks `RebootPending`/`RebootRequired` first; if no reboot is pending, stops `wuauserv`/`bits` cleanly, clears `SoftwareDistribution\Download` (preserving `DataStore`), restores services, and runs `Delete-DeliveryOptimizationCache`. |
| **E** | **Explorer & INetCache Cleanup** | Cleans `INetCache` (skipping `container.dat`), stale `Windows\Caches\*.db`, and `Explorer\*.tmp`, then refreshes icon associations (`ie4uinit.exe -show`). **Preserves Quick Access pins (`AutomaticDestinations`).** |
| **F** | **Font Cache & Store LocalCache** | Stops `FontCache` cleanly, removes `FontCache\*.dat`, restarts `FontCache`, and clears Microsoft Store `LocalCache` without launching the `wsreset.exe` GUI. |
| **G** | **GPU & DirectX Stale Shaders** | Prunes only shader files older than **30 days** (`720` hours) in DirectX, NVIDIA (`DXCache`/`GLCache`/`NV_Cache`), AMD, and Intel shader caches to avoid game recompilation stutter. |
| **H** | **Hibernation (`hiberfil.sys`) Audit** | Reports `hiberfil.sys` size and `HiberbootEnabled`. Protects laptops; on Desktops lets you disable Hibernate (`powercfg /h off`), switch to Reduced mode, or keep current settings. |
| **I** | **Indexing (`Windows Search`) Health** | Cleans Search `LocalCache`, inspects `WSearch` service status, and reports `Windows.db`/`Windows.edb` size (warns if bloated `>4 GB` without breaking search). |
| **J** | **Junk Event Logs Selective Trim** | Clears only oversized (`>20 MB`) non-Security event logs via `wevtutil.exe cl`. Keeps the `Security` audit log intact. |
| **K** | **Known Safe `cleanmgr` Cleanup** | Configures `VolumeCaches` `StateFlags0100` for safe system caches, explicitly locks `DownloadsFolder=0` and `D3D Shader Cache=0`, and runs `cleanmgr.exe /sagerun:100` with a 180s timeout watchdog. |
| **L** | **Local App Disposable Caches** | Cleans cache folders for VS Code, Discord, Teams (Classic & New), Steam `htmlcache`, and `ElevatedDiagnostics` (plus `pip`, `NuGet`, and `npm` caches when `/DEVCACHE` is passed). |
| **M** | **Microsoft Component Store (`WinSxS`)** | Runs `Dism.exe /Online /Cleanup-Image /StartComponentCleanup` (or `/AnalyzeComponentStore` in `/DRYRUN`) to remove superseded component versions safely. |

### Part 2: `[N–Z]` Windows Speed Optimizer, System Health & Reporting

| ID | Strategy | Exact Optimization & Verification |
| :---: | :--- | :--- |
| **N** | **Network Stack & DNS Tuning** | Runs `ipconfig /flushdns`, `arp -d *`, `nbtstat -R`, and enforces `netsh int tcp set global autotuninglevel=normal` and `rss=enabled`. |
| **O** | **OS Drive Optimization (`defrag /C /O`)** | Verifies NTFS/ReFS TRIM (`DisableDeleteNotify = 0`) and runs `defrag.exe /C /O /H` (TRIM/Retrim on SSD/NVMe, defrag on HDD) across all fixed volumes. |
| **P** | **Power Plan (Hardware-Aware)** | Saves active GUID; activates **Ultimate Performance** (or **High Performance** fallback) on Desktops while respecting Modern Standby and preserving battery plans on Laptops. |
| **Q** | **Quick NTFS `fsutil` Tuning** | Sets `memoryusage 2` (if RAM &ge; 4 GB), `disablelastaccess 1` (stops redundant read timestamp writes), and `disable8dot3 1` (skips legacy 8.3 short-name overhead). |
| **R** | **Recycle Bin (All Drives)** | Runs `Clear-RecycleBin -Force` cleanly via the Windows Shell API across every mounted drive. |
| **S** | **Startup Audit & Zero Startup Delay** | Lists active Registry `Run` entries, sets `StartupDelayInMSec = 0`, and disables `RetailDemo` if present while leaving Defender, Update, Firewall, and core services untouched. |
| **T** | **Timer Hygiene & Shutdown Timeouts** | Checks `bcdedit /enum {current}` and removes forced `useplatformclock=Yes` if previously added; sets balanced `MenuShowDelay` (`100`), `WaitToKillAppTimeout` (`3000`), `HungAppTimeout` (`2000`), and `WaitToKillServiceTimeout` (`3000`). |
| **U** | **UWP Promoted Bloat Prevention** | Disables silent Store ad-app installs and Windows Consumer Features via `ContentDeliveryManager` and `CloudContent` policies without uninstalling any existing apps. |
| **V** | **Visual Effects (Balanced Snappy)** | Sets `VisualFXSetting = 3`, disables sluggish animations (`MinAnimate = 0`, `TaskbarAnimations = 0`), and keeps ClearType (`FontSmoothing = 2`) & thumbnails (`IconsOnly = 0`) crisp. |
| **W** | **Windows OS Integrity Check** | Runs `Dism.exe /Online /Cleanup-Image /CheckHealth` (with full `/RestoreHealth`, `sfc /scannow`, `chkdsk /scan`, and optional `winsock`/`ip` reset in Option `[4]` / `/REPAIR`). |
| **X** | **Xbox GameDVR Off & Game Mode On** | Enables `AutoGameModeEnabled = 1`, disables background `GameDVR` capture overhead (`GameDVR_Enabled = 0`, `AppCaptureEnabled = 0`, `AllowGameDVR = 0`), and reports `HwSchMode`. |
| **Y** | **Your Storage Health & `<15%` Alert** | Audits fixed drives (`NTFS`/size/free space %), flags `<15%` free space (prevents SSD write slowdown), and reports `Get-PhysicalDisk` health where supported. |
| **Z** | **Zero-Clutter Prefetch & Summary** | Prunes `30+ day` stale `*.pf` files only, re-checks pending reboot flags, calculates total tracked/freed space (`MB`/`GB`), and saves the timestamped session log. |

---

## Quick Start

1. **Download** [WSOC - Windows Speed Optimizer & Junk Cleaner.bat](https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner/blob/main/WSOC%20-%20Windows%20Speed%20Optimizer%20%26%20Junk%20Cleaner.bat) (or clone the repository):
   ```powershell
   git clone https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner.git
   cd windows-speed-optimizer-junk-cleaner
   ```
2. **Preview safely first (no changes made):**
   ```cmd
   "WSOC - Windows Speed Optimizer & Junk Cleaner.bat" /ALL /DRYRUN
   ```
3. **Run interactively:** Double-click `WSOC - Windows Speed Optimizer & Junk Cleaner.bat` (auto-prompts for UAC Administrator elevation) and choose from the menu:
   - `[1]` **FULL A-Z OPTIMIZATION** — Complete Junk Cleaner + Speed Optimizer
   - `[2]` **A-M JUNK CLEANER ONLY** — Temps, Browsers, WU Cache, WinSxS, Logs + `R` & `Z`
   - `[3]` **N-Z SPEED BOOSTER ONLY** — TRIM/Defrag, Power, NTFS, Net, UI, GameMode
   - `[4]` **DEEP REPAIR & RECOVERY** — `DISM /RestoreHealth` + `SFC /scannow` + `CHKDSK /scan` + optional Net Reset
   - `[5]` **SYSTEM DIAGNOSTICS** — Read-only Disk, SMART, Caches & Health
   - `[6]` **SELECTIVE A-Z RUNNER** — Run any comma-separated letters (e.g., `A,B,D,N,O,Z`)
   - `[7]` **TOGGLE DRY-RUN MODE** — Simulate any flow without modifying files or registry
   - `[8]` **CREATE RESTORE POINT / OPEN LOGS & BACKUPS**
   - `[9]` **RESTORE DEFAULTS** — Revert WSOC registry, power plan, and `fsutil` changes

---

## Command-Line Options

| Flag | Description |
| :--- | :--- |
| `/ALL` or `--all` | Run complete safe A–Z Junk Cleaner & Speed Optimizer |
| `/CLEAN` | Run A–M Junk Cleaner + `R` (Recycle Bin) + `Z` (Stale Prefetch & Summary) |
| `/BOOST` | Run N–Z Speed Optimizer & System Tuning |
| `/REPAIR` | Run Deep Repair standalone or after `/ALL`, `/CLEAN`, or `/BOOST` (`DISM /RestoreHealth`, `sfc /scannow`, `chkdsk /scan`, optional Winsock/IP reset) |
| `/DIAG` | Run read-only Diagnostics (`H`, `I`, `S`, `Y`) |
| `/MODULE:A,B,N` | Run only the specified A–Z modules (also accepts `/ONLY:A,B,N`) |
| `/RESTORE` | Revert registry, power plan, and `fsutil` tweaks from the latest WSOC backup |
| `/DRYRUN` | Preview every cleanup path, estimated MB, registry change, or `/RESTORE` rollback with zero modifications |
| `/SILENT` or `/YES` | Unattended mode (skips prompts/pauses; preserves safe defaults) |
| `/HIBEROFF` | Allow disabling hibernation on Desktops during `/SILENT` mode |
| `/DEVCACHE` | Include `pip`, `NuGet`, and `npm` package caches in module `[L]` |
| `/HELP` or `/?` | Print command usage and the A–Z strategy map |

**Examples:**
```cmd
:: Preview full A-Z cleanup & tuning without touching anything
"WSOC - Windows Speed Optimizer & Junk Cleaner.bat" /ALL /DRYRUN /SILENT

:: Run only Temp, Browser Cache, Network, Drive TRIM/Defrag, and Summary
"WSOC - Windows Speed Optimizer & Junk Cleaner.bat" /MODULE:A,B,N,O,Z

:: Revert all WSOC registry, power plan, and fsutil changes
"WSOC - Windows Speed Optimizer & Junk Cleaner.bat" /RESTORE
```

---

## Safety, Dry-Run & Rollback Architecture

- **Logs & Backups Location:** Saved under `%ProgramData%\WSOC\` (with automatic fallback to `%LOCALAPPDATA%\WSOC\` or `%TEMP%\WSOC\` if restricted):
  - `Logs\WSOC_<timestamp>.log` — Complete line-by-line execution record
  - `Backups\Backup_<timestamp>\reg_backup.csv` — Exact pre-edit existence, value type, and data for every modified registry entry
  - `Backups\Backup_<timestamp>\system_state.json` — Original active Power Plan GUID and `fsutil` settings (`MemoryUsage`, `DisableLastAccess`, `Disable8dot3`)
- **System Restore Point:** Prompts (or creates automatically in `/SILENT` optimization flows) via `Checkpoint-Computer` when System Restore is available.
- **Rollback Scope:** `/RESTORE` reverts the backed-up registry entries, original active Power Plan GUID, and the three `fsutil` settings (`MemoryUsage`, `DisableLastAccess`, `Disable8dot3`). Changes to `hiberfil.sys`, `DisableDeleteNotify`, `useplatformclock`, and `RetailDemo` are logged for manual or System Restore Point reversal.
- **Built-in Protections:** Never touches `Downloads`, browser passwords/cookies, Windows Defender, Firewall, `WinSxS` files directly, or active `Prefetch` files.

---

## Frequently Asked Questions

### Is WSOC safe for Windows 11 and SSDs?
Yes. WSOC detects SSD vs. HDD storage automatically via `defrag.exe /C /O /H`, sending **TRIM/Retrim** commands to SSDs/NVMe drives rather than traditional sector defragmentation, and alerts you if any fixed drive drops below `15%` free space.

### Will WSOC delete my Downloads folder, browser passwords, or saved logins?
No. `DownloadsFolder` is explicitly locked to `StateFlags0100 = 0` in `cleanmgr`, protected user directories (`Downloads`, `Documents`, `Desktop`, `Pictures`, `Videos`, `Music`) are blocked inside `:CleanSpecList`, and browser cleanup targets only disposable HTTP/GPU/code caches while preserving `Cookies`, `Login Data`, `Bookmarks`, `History`, and `places.sqlite`.

### Why doesn't WSOC wipe all of `C:\Windows\Prefetch` or disable Windows Defender?
Deleting active `Prefetch` files (`layout.ini`, recent `.pf`) slows down Windows boot and application launches because Windows must rebuild them from scratch; WSOC prunes only stale `.pf` files older than 30 days. Likewise, WSOC never disables Windows Defender, Windows Firewall, or core OS security services.

### Why does WSOC work on Windows 11 24H2 / 26H2 when older scripts fail?
Microsoft removed `wmic` by default in modern Windows 11 builds (`24H2+`). WSOC has zero `wmic` calls and uses .NET (`[System.IO.DriveInfo]`, `ComputerInfo`, `SystemInformation.PowerStatus`) alongside standard `System32` utilities.

### How do I preview or undo WSOC changes?
Run with `/DRYRUN` (or choose menu option `[7]`) to simulate the entire run first. To undo registry, power plan, and `fsutil` tweaks later, run `/RESTORE` (or choose menu option `[9]`).

---

## Checksum Verification (SHA-256)

Verify the standalone script integrity in PowerShell before running:

```powershell
Get-FileHash ".\WSOC - Windows Speed Optimizer & Junk Cleaner.bat" -Algorithm SHA256
```

- **Standalone Script (`WSOC - Windows Speed Optimizer & Junk Cleaner.bat`):**
  ```text
  111DD1CA483BC36824010DCD27E837C9D888A7A98A94C57FD7F1272A8691EE4F
  ```
- **Release ZIP Archive (`WSOC-v2.0.0-Windows-Speed-Optimizer-Junk-Cleaner.zip`):** Verify against `SHA256SUMS.txt` attached on the [v2.0.0 GitHub Release](https://github.com/xpert4cyber/windows-speed-optimizer-junk-cleaner/releases/latest) or on the [Official Website](https://www.wsoctool.com/#features).

---

## Project Files

- [WSOC - Windows Speed Optimizer & Junk Cleaner.bat](./WSOC%20-%20Windows%20Speed%20Optimizer%20%26%20Junk%20Cleaner.bat) — Main A–Z optimizer & cleaner executable batch tool
- [assets/wsoc-hero.svg](./assets/wsoc-hero.svg) — Animated GitHub hero banner
- [assets/wsoc-download-cta.svg](./assets/wsoc-download-cta.svg) — Animated big download & website CTA button
- [assets/wsoc-architecture.svg](./assets/wsoc-architecture.svg) — Animated 4-stage pipeline diagram
- [assets/wsoc-terminal-demo.svg](./assets/wsoc-terminal-demo.svg) — Animated Windows Terminal preview
- [LICENSE](./LICENSE) — MIT License (Copyright (c) 2026 Xpert4Cyber)
- [SHA256SUMS.txt](./SHA256SUMS.txt) — SHA-256 verification checksums for the standalone script and release ZIP archive
