# Contributing to WSOC Enterprise

Thank you for helping keep **WSOC (Windows Speed Optimizer & Command Center)** the safest, most transparent open-source Windows optimization suite!

## Core Engineering Rules (Non-Negotiable)

1. **Zero Snake-Oil Tweaks:** Every optimization must be Microsoft-documented or empirically safe on modern Windows 10/11 (24H2 / 26H2+). Do not submit HPET forcing (`useplatformclock`), `autotuninglevel=disabled`, active Prefetch wiping, or blanket registry cleaners.
2. **Never Weaken Security:** Never disable Windows Defender, Firewall, SmartScreen, UAC, or VBS/HVCI silently. Security-vs-FPS trade-offs must be advisory-only.
3. **Zero `wmic` Calls:** Always use .NET APIs, CIM (`Get-CimInstance`), Win32 P/Invoke, or System32 tools.
4. **Full Reversibility & Dry-Run:** Every registry/power/fsutil modification must support `dryRun` and snapshot prior values via `BackupVaultService`.
5. **Zero External Dependencies:** Keep `WSOC.Core` and `WSOC.App` free of unnecessary third-party packages.

## Local Build & Test

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 10/11:

```powershell
dotnet build WSOC.sln -c Release
dotnet run --project tests/WSOC.Tests/WSOC.Tests.csproj -c Release
```

## Submitting Pull Requests

- Ensure all `WSOC.Tests` checks pass with `0 FAILED`.
- Keep all functionality 100% built into `WSOC.exe` (do not add `.bat` scripts).
- Avoid unrequested edits to unrelated files or the 500+ static guide HTML pages.
- Document safety guards, rollback behavior, and Windows build compatibility in your PR description.
