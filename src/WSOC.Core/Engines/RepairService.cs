using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

public sealed class RepairService
{
    private readonly WsocLogger _logger;

    public RepairService(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<(bool Succeeded, string Summary)> RunDismCheckHealthAsync(Action<string>? onLine = null, CancellationToken ct = default)
        => await RunToolAsync("DISM-CHK", "DISM /CheckHealth", ProcessRunner.System32Tool("Dism.exe"),
            ["/Online", "/Cleanup-Image", "/CheckHealth"], 120_000, onLine, ct).ConfigureAwait(false);

    public async Task<(bool Succeeded, string Summary)> RunDismScanHealthAsync(Action<string>? onLine = null, CancellationToken ct = default)
        => await RunToolAsync("DISM-SCAN", "DISM /ScanHealth", ProcessRunner.System32Tool("Dism.exe"),
            ["/Online", "/Cleanup-Image", "/ScanHealth"], 600_000, onLine, ct).ConfigureAwait(false);

    public async Task<(bool Succeeded, string Summary)> RunDismRestoreHealthAsync(Action<string>? onLine = null, CancellationToken ct = default)
        => await RunToolAsync("DISM-FIX", "DISM /RestoreHealth", ProcessRunner.System32Tool("Dism.exe"),
            ["/Online", "/Cleanup-Image", "/RestoreHealth"], 900_000, onLine, ct).ConfigureAwait(false);

    public async Task<(bool Succeeded, string Summary)> RunSfcScanNowAsync(Action<string>? onLine = null, CancellationToken ct = default)
        => await RunToolAsync("SFC", "SFC /scannow", ProcessRunner.System32Tool("sfc.exe"),
            ["/scannow"], 600_000, onLine, ct).ConfigureAwait(false);

    public async Task<(bool Succeeded, string Summary)> RunChkdskScanAsync(Action<string>? onLine = null, CancellationToken ct = default)
    {
        var sysDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        return await RunToolAsync("CHKDSK", $"CHKDSK {sysDrive} /scan", ProcessRunner.System32Tool("chkdsk.exe"),
            [sysDrive, "/scan"], 300_000, onLine, ct).ConfigureAwait(false);
    }

    public async Task RunFullDeepRepairAsync(bool includeWinsockReset, Action<string>? onLine = null, CancellationToken ct = default)
    {
        _logger.Section("REPAIR", "Deep Windows Integrity, Component Store & Storage Repair");
        await RunDismRestoreHealthAsync(onLine, ct).ConfigureAwait(false);
        await RunSfcScanNowAsync(onLine, ct).ConfigureAwait(false);
        await RunChkdskScanAsync(onLine, ct).ConfigureAwait(false);
        if (includeWinsockReset)
        {
            await RunToolAsync("NET-RST", "netsh winsock reset", ProcessRunner.System32Tool("netsh.exe"),
                ["winsock", "reset"], 30_000, onLine, ct).ConfigureAwait(false);
            await RunToolAsync("NET-RST", "netsh int ip reset", ProcessRunner.System32Tool("netsh.exe"),
                ["int", "ip", "reset"], 30_000, onLine, ct).ConfigureAwait(false);
        }
    }

    private async Task<(bool Succeeded, string Summary)> RunToolAsync(
        string moduleId,
        string label,
        string exe,
        string[] args,
        int timeoutMs,
        Action<string>? onLine,
        CancellationToken ct)
    {
        _logger.Section(moduleId, label);
        onLine?.Invoke($"[*] Starting {label}...");
        var res = await ProcessRunner.RunAsync(exe, args, timeoutMs, line =>
        {
            var clean = line.Replace("\0", "").Trim();
            if (!string.IsNullOrEmpty(clean))
                onLine?.Invoke(clean);
        }, ct).ConfigureAwait(false);

        var ok = res.ExitCode == 0 && !res.TimedOut;
        var msg = res.TimedOut
            ? $"{label} timed out."
            : (ok ? $"{label} completed successfully ({res.Duration.TotalSeconds:N1}s)." : $"{label} exited with code {res.ExitCode} (ensure Administrator elevation).");
        _logger.Log(ok ? LogLevel.Ok : LogLevel.Warn, moduleId, msg);
        onLine?.Invoke(msg);
        return (ok, msg);
    }
}
