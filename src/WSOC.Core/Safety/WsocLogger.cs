using System.Collections.Concurrent;
using System.Text;
using Wsoc.Core.Models;

namespace Wsoc.Core.Safety;

public sealed class WsocLogger
{
    private readonly object _fileLock = new();
    private readonly ConcurrentQueue<LogEntry> _entries = new();
    private readonly int _maxMemoryEntries;

    public string WorkspaceDir { get; }
    public string LogsDir { get; }
    public string BackupsDir { get; }
    public string LogFilePath { get; }

    public event Action<LogEntry>? EntryLogged;

    public WsocLogger(string? preferredWorkspaceDir = null, int maxMemoryEntries = 5000)
    {
        _maxMemoryEntries = maxMemoryEntries;
        WorkspaceDir = ResolveWritableWorkspace(preferredWorkspaceDir);
        LogsDir = Path.Combine(WorkspaceDir, "Logs");
        BackupsDir = Path.Combine(WorkspaceDir, "Backups");

        Directory.CreateDirectory(LogsDir);
        Directory.CreateDirectory(BackupsDir);

        var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        LogFilePath = Path.Combine(LogsDir, $"WSOC_{ts}.log");
    }

    public static string ResolveWritableWorkspace(string? preferred = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(preferred))
            candidates.Add(preferred);

        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "WSOC"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WSOC"));
        candidates.Add(Path.Combine(Path.GetTempPath(), "WSOC"));

        foreach (var dir in candidates)
        {
            try
            {
                var logs = Path.Combine(dir, "Logs");
                var backups = Path.Combine(dir, "Backups");
                Directory.CreateDirectory(logs);
                Directory.CreateDirectory(backups);
                var probe = Path.Combine(logs, $".probe_{Guid.NewGuid():N}");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return dir;
            }
            catch
            {
                // Try next fallback location
            }
        }

        return Path.Combine(Path.GetTempPath(), "WSOC");
    }

    public void Log(LogLevel level, string module, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, module, message);
        _entries.Enqueue(entry);
        while (_entries.Count > _maxMemoryEntries && _entries.TryDequeue(out _)) { }

        try
        {
            lock (_fileLock)
            {
                File.AppendAllText(LogFilePath, entry.FormattedLine + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never crash optimization flows
        }

        EntryLogged?.Invoke(entry);
    }

    public void Info(string module, string message) => Log(LogLevel.Info, module, message);
    public void Ok(string module, string message) => Log(LogLevel.Ok, module, message);
    public void Warn(string module, string message) => Log(LogLevel.Warn, module, message);
    public void Error(string module, string message) => Log(LogLevel.Error, module, message);
    public void DryRun(string module, string message) => Log(LogLevel.DryRun, module, message);
    public void Skip(string module, string message) => Log(LogLevel.Skip, module, message);
    public void Blocked(string module, string message) => Log(LogLevel.Blocked, module, message);
    public void Section(string module, string title) => Log(LogLevel.Section, module, $"--- {title} ---");

    public IReadOnlyList<LogEntry> GetEntries() => _entries.ToArray();

    public void ClearMemory()
    {
        while (_entries.TryDequeue(out _)) { }
    }
}
