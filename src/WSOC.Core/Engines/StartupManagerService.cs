using System.Text.Json;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Safe Startup Manager with Authenticode digital signature verification,
/// suspicious-path detection, and reversible enable/disable (stores disabled Run values
/// inside WSOC's dedicated subkey instead of deleting them).
/// </summary>
public sealed class StartupManagerService
{
    private readonly WsocLogger _logger;
    private const string WsocDisabledSuffix = @"\WSOC_DisabledRun";

    private static readonly (string Scope, string HiveLabel, RegistryKey Root, string SubKey)[] RunLocations =
    [
        ("User", "HKCU", Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run"),
        ("Machine", "HKLM", Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run"),
        ("Machine (32-bit)", "HKLM", Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run")
    ];

    public StartupManagerService(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<IReadOnlyList<StartupEntryInfo>> ListAllAsync(bool includeSignatures = true, CancellationToken ct = default)
    {
        var raw = new List<(string Id, string Name, string Cmd, string ExePath, string Location, string Scope, bool Enabled)>();

        foreach (var (scope, hiveLabel, root, subKey) in RunLocations)
        {
            ReadRunKey(raw, root, subKey, $"{hiveLabel}\\{subKey}", scope, enabled: true);
            ReadRunKey(raw, root, subKey + WsocDisabledSuffix, $"{hiveLabel}\\{subKey}", scope, enabled: false);
        }

        // Also inspect Startup folders
        AddStartupFolderEntries(raw, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Startup Folder (User)", "User");
        AddStartupFolderEntries(raw, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "Startup Folder (All Users)", "Machine");

        var sigMap = new Dictionary<string, (string Status, string Publisher)>(StringComparer.OrdinalIgnoreCase);
        if (includeSignatures)
        {
            var uniquePaths = raw.Select(r => r.ExePath)
                .Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(40)
                .ToList();
            if (uniquePaths.Count > 0)
                sigMap = await BatchVerifySignaturesAsync(uniquePaths, ct).ConfigureAwait(false);
        }

        return raw.Select(r =>
        {
            var (sigSt, pub) = sigMap.TryGetValue(r.ExePath, out var info) ? info : ("Unknown", "");
            var susp = IsSuspiciousStartupPath(r.ExePath, r.Cmd);
            return new StartupEntryInfo(r.Id, r.Name, r.Cmd, r.ExePath, r.Location, r.Scope, r.Enabled, sigSt, pub, susp);
        }).OrderByDescending(e => e.IsSuspiciousPath)
          .ThenByDescending(e => e.IsEnabled)
          .ThenBy(e => e.Name)
          .ToList();
    }

    public (bool Succeeded, string Message) SetRegistryEntryEnabled(StartupEntryInfo entry, bool enable)
    {
        if (entry.Location.StartsWith("Startup Folder", StringComparison.OrdinalIgnoreCase))
            return (false, "Startup folder shortcuts can be managed from Explorer; WSOC toggles Registry Run entries safely.");

        try
        {
            var (root, subKey) = BackupVaultService.SplitHivePath(entry.Location);
            var activeKeyPath = subKey;
            var disabledKeyPath = subKey + WsocDisabledSuffix;

            var srcPath = enable ? disabledKeyPath : activeKeyPath;
            var dstPath = enable ? activeKeyPath : disabledKeyPath;

            using var src = root.OpenSubKey(srcPath, writable: true);
            if (src is null || !src.GetValueNames().Contains(entry.Name, StringComparer.OrdinalIgnoreCase))
                return (false, $"Entry '{entry.Name}' not found in {srcPath}.");

            var val = src.GetValue(entry.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            var kind = src.GetValueKind(entry.Name);

            using var dst = root.CreateSubKey(dstPath, writable: true);
            if (val is not null) dst.SetValue(entry.Name, val, kind);
            src.DeleteValue(entry.Name, throwOnMissingValue: false);

            var msg = $"{(enable ? "Enabled" : "Disabled")} startup item '{entry.Name}' cleanly (reversible).";
            _logger.Ok("STARTUP", msg);
            return (true, msg);
        }
        catch (UnauthorizedAccessException)
        {
            return (false, $"Administrator elevation required to modify {entry.Location}.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static void ReadRunKey(
        List<(string, string, string, string, string, string, bool)> list,
        RegistryKey root,
        string subKey,
        string displayLoc,
        string scope,
        bool enabled)
    {
        try
        {
            using var k = root.OpenSubKey(subKey, writable: false);
            if (k is null) return;
            foreach (var name in k.GetValueNames())
            {
                var cmd = k.GetValue(name)?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(name)) continue;
                var exe = ExtractExecutablePath(cmd);
                list.Add(($"{displayLoc}|{name}|{enabled}", name, cmd, exe, displayLoc, scope, enabled));
            }
        }
        catch { }
    }

    private static void AddStartupFolderEntries(
        List<(string, string, string, string, string, string, bool)> list,
        string folder,
        string label,
        string scope)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
        try
        {
            foreach (var file in Directory.GetFiles(folder))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(($"{label}|{name}", name, file, file, label, scope, true));
            }
        }
        catch { }
    }

    public static string ExtractExecutablePath(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return "";
        var trimmed = Environment.ExpandEnvironmentVariables(command.Trim());
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            if (end > 1) return trimmed[1..end];
        }
        var exeIdx = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeIdx > 0) return trimmed[..(exeIdx + 4)].Trim();
        var sp = trimmed.IndexOf(' ');
        return sp > 0 ? trimmed[..sp] : trimmed;
    }

    public static bool IsSuspiciousStartupPath(string exePath, string command)
    {
        var text = $"{exePath} {command}".ToLowerInvariant();
        return text.Contains(@"\temp\") ||
               text.Contains(@"\downloads\") ||
               text.Contains(@"\public\") ||
               text.Contains("powershell -enc") ||
               text.Contains("mshta ");
    }

    public static bool IsProtectedStartupEntry(StartupEntryInfo entry)
    {
        var text = $"{entry.Name} {entry.ExecutablePath} {entry.Publisher}".ToLowerInvariant();
        if (text.Contains("securityhealth") || text.Contains("windows defender") || text.Contains("msmpeng"))
            return true;
        if (entry.Publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase) &&
            entry.SignatureStatus.Equals("Valid", StringComparison.OrdinalIgnoreCase))
            return true;
        if (entry.Location.StartsWith("Startup Folder", StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private static async Task<Dictionary<string, (string Status, string Publisher)>> BatchVerifySignaturesAsync(
        IReadOnlyList<string> paths,
        CancellationToken ct)
    {
        var env = new Dictionary<string, string>
        {
            ["WSOC_SIG_PATHS"] = string.Join("|||", paths)
        };
        const string script =
            "$arr = $env:WSOC_SIG_PATHS -split '\\|\\|\\|'; $res = @(); " +
            "foreach ($p in $arr) { if (-not $p) { continue }; " +
            "  try { $s = Get-AuthenticodeSignature -LiteralPath $p -EA Stop; " +
            "        $pub = if ($s.SignerCertificate) { $s.SignerCertificate.Subject.Split(',')[0].Replace('CN=','') } else { '' }; " +
            "        $res += @{ Path=$p; Status=[string]$s.Status; Publisher=$pub } } " +
            "  catch { $res += @{ Path=$p; Status='Unknown'; Publisher='' } } }; " +
            "ConvertTo-Json -InputObject $res -Compress";

        var r = await ProcessRunner.RunPowerShellAsync(script, 25_000, env, ct: ct).ConfigureAwait(false);
        var map = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        var json = r.StdOut.Trim();
        if (string.IsNullOrWhiteSpace(json) || !json.StartsWith('[')) return map;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var p = el.GetProperty("Path").GetString() ?? "";
                var st = el.GetProperty("Status").GetString() ?? "Unknown";
                var pub = el.GetProperty("Publisher").GetString() ?? "";
                if (!string.IsNullOrEmpty(p)) map[p] = (st, pub);
            }
        }
        catch { }
        return map;
    }
}
