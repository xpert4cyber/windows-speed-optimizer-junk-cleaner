using System.Diagnostics;
using System.Text;

namespace Wsoc.Core.Safety;

public sealed record ProcessExecutionResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    bool TimedOut,
    TimeSpan Duration);

public static class ProcessRunner
{
    public static string System32Tool(string exeName)
    {
        var sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var candidate = Path.Combine(sys32, exeName);
        return File.Exists(candidate) ? candidate : exeName;
    }

    public static async Task<ProcessExecutionResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        int timeoutMs = 180_000,
        Action<string>? onOutputLine = null,
        CancellationToken ct = default,
        IDictionary<string, string>? environmentVariables = null)
    {
        var sw = Stopwatch.StartNew();
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        if (environmentVariables is not null)
        {
            foreach (var kv in environmentVariables)
                psi.Environment[kv.Key] = kv.Value;
        }

        using var process = new Process { StartInfo = psi };
        var stdOutBuilder = new StringBuilder();
        var stdErrBuilder = new StringBuilder();
        var outLock = new object();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (outLock) stdOutBuilder.AppendLine(e.Data);
            onOutputLine?.Invoke(e.Data);
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is null) return;
            lock (outLock) stdErrBuilder.AppendLine(e.Data);
            onOutputLine?.Invoke(e.Data);
        };

        try
        {
            if (!process.Start())
                return new ProcessExecutionResult(-1, "", "Failed to start process.", false, sw.Elapsed);
        }
        catch (Exception ex)
        {
            return new ProcessExecutionResult(-1, "", ex.Message, false, sw.Elapsed);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = new CancellationTokenSource(timeoutMs);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(timeoutCts.Token, ct);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = timeoutCts.IsCancellationRequested && !ct.IsCancellationRequested;
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Best effort termination
            }
        }

        sw.Stop();
        lock (outLock)
        {
            return new ProcessExecutionResult(
                timedOut ? -2 : (process.HasExited ? process.ExitCode : -3),
                stdOutBuilder.ToString().TrimEnd(),
                stdErrBuilder.ToString().TrimEnd(),
                timedOut,
                sw.Elapsed);
        }
    }

    public static Task<ProcessExecutionResult> RunPowerShellAsync(
        string script,
        int timeoutMs = 60_000,
        IDictionary<string, string>? env = null,
        Action<string>? onOutputLine = null,
        CancellationToken ct = default)
    {
        var psExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe");
        if (!File.Exists(psExe))
            psExe = "powershell.exe";

        var args = new[]
        {
            "-NoProfile",
            "-NonInteractive",
            "-ExecutionPolicy", "Bypass",
            "-Command", script
        };

        return RunAsync(psExe, args, timeoutMs, onOutputLine, ct, env);
    }

    public static bool TryLaunchUri(string uriOrSettings)
    {
        if (string.IsNullOrWhiteSpace(uriOrSettings)) return false;
        var allowed = uriOrSettings.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                      uriOrSettings.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) ||
                      uriOrSettings.StartsWith("windowsdefender:", StringComparison.OrdinalIgnoreCase);
        if (!allowed) return false;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uriOrSettings,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryOpenPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
