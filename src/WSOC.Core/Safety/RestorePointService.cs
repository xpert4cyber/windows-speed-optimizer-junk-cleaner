using System.Text.Json;
using Wsoc.Core.Models;

namespace Wsoc.Core.Safety;

public sealed class RestorePointService
{
    private readonly WsocLogger _logger;

    public RestorePointService(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<(bool Succeeded, string Message)> CreateAsync(
        string description = "WSOC Enterprise Pre-Optimization Backup",
        CancellationToken ct = default)
    {
        _logger.Info("RESTORE-PT", $"Creating System Restore Point: {description}");
        var env = new Dictionary<string, string>
        {
            ["WSOC_RP_DESC"] = description,
            ["WSOC_SYS_DRIVE"] = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:"
        };
        const string script =
            "try { " +
            "  Enable-ComputerRestore -Drive ($env:WSOC_SYS_DRIVE + '\\') -ErrorAction SilentlyContinue; " +
            "  Checkpoint-Computer -Description $env:WSOC_RP_DESC -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop; " +
            "  Write-Output 'OK|System Restore Point created successfully.' " +
            "} catch { " +
            "  Write-Output ('WARN|' + $_.Exception.Message) " +
            "}";

        var res = await ProcessRunner.RunPowerShellAsync(script, 60_000, env, ct: ct).ConfigureAwait(false);
        var line = res.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        if (line.StartsWith("OK|", StringComparison.Ordinal))
        {
            var msg = line[3..];
            _logger.Ok("RESTORE-PT", msg);
            return (true, msg);
        }
        var errMsg = line.StartsWith("WARN|", StringComparison.Ordinal)
            ? line[5..]
            : (string.IsNullOrWhiteSpace(res.StdErr) ? "Restore Point skipped or throttled by Windows (24h frequency limit or disabled)." : res.StdErr);
        _logger.Warn("RESTORE-PT", errMsg);
        return (false, errMsg);
    }

    public async Task<IReadOnlyList<RestorePointInfo>> ListAsync(CancellationToken ct = default)
    {
        const string script =
            "try { " +
            "  $rps = @(Get-ComputerRestorePoint -ErrorAction Stop | Select-Object SequenceNumber, Description, " +
            "    @{N='CreationTime';E={try{[Management.ManagementDateTimeConverter]::ToDateTime($_.CreationTime).ToString('yyyy-MM-dd HH:mm')}catch{$_.CreationTime}}}, " +
            "    @{N='RestorePointType';E={[string]$_.RestorePointType}}); " +
            "  ConvertTo-Json -InputObject $rps -Compress " +
            "} catch { Write-Output '[]' }";

        var res = await ProcessRunner.RunPowerShellAsync(script, 25_000, ct: ct).ConfigureAwait(false);
        var json = res.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(json) || !json.StartsWith('['))
            return [];

        try
        {
            return JsonSerializer.Deserialize<List<RestorePointInfo>>(json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public bool OpenWindowsSystemRestoreUi()
    {
        return ProcessRunner.TryOpenPath(ProcessRunner.System32Tool("rstrui.exe"));
    }
}
