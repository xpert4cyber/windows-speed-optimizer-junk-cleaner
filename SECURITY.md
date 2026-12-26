# Security Policy

## Supported Versions

| Version | Edition | Security Updates |
| :--- | :--- | :--- |
| **3.0.x** | WSOC Enterprise (`WSOC.exe` native desktop GUI + built-in CLI) | Actively Supported |

## Security Design Principles

WSOC Enterprise is engineered with strict defense-in-depth safeguards:

- **100% Native Built-In Executable (`WSOC.exe`):** Zero batch scripts, zero installer bundlers, zero third-party executables.
- **Zero Third-Party NuGet Dependencies:** Pure .NET 10 BCL + WPF + Win32/CIM/System32 APIs (minimal supply-chain attack surface).
- **Principle of Least Privilege (`asInvoker`):** Launches without demanding Administrator elevation; read-only scans, Dry-Run simulations, Lynis-style security audits, Windows Event Log inventory, driver inventory, and network benchmarks run cleanly without UAC.
- **Zero Telemetry & Offline-First:** No background phones-home, no ads, no analytics embedded inside `WSOC.exe`. Audio cues are synthesized locally in memory.
- **Protected-Root & Junction Guards:** Hard deny-list refuses `C:\`, `Windows`, `System32`, `WinSxS`, `Downloads`, `Documents`, `Desktop`, `Pictures`, `Videos`, `Music`, and WSOC's own workspace directory. NTFS reparse points/junctions are always skipped.
- **No Silent Security Weakening:** WSOC never disables Windows Defender, Firewall, SmartScreen, UAC, or Core Isolation / Memory Integrity (HVCI).
- **Lossless Rollback & Integrity:** Exact pre-edit registry snapshots (`reg_backup.csv`), Power Plan GUID, and `fsutil` states (`system_state.json`) are saved before any live system edit or hardening remediation. Exported reports include a SHA-256 digest.

## Reporting a Vulnerability

Please report security vulnerabilities responsibly via GitHub Security Advisories or email **xpert4cyber@gmail.com** with affected version, Windows build, and reproduction steps.
