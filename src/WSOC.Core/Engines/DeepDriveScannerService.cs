using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

/// <summary>
/// Uncapped, high-accuracy all-drives deep scanner:
/// - Walks EVERY ready fixed drive and directory iteratively (zero depth cap, zero 300/1500 file cap).
/// - Maps every log file to Windows OS subsystems or its exact registered Installed Application.
/// - Detects high-confidence unnecessary junk (temp/crash/cache leftovers) and advisory upgrade folders.
/// - Hardened against NTFS reparse/junction loops, OneDrive/cloud recall-on-access placeholders,
///   access-denied crashes, active fresh (&lt;1h) files, Defender/WSOC files, and user personal folders.
/// </summary>
public sealed class DeepDriveScannerService
{
    private readonly WsocLogger _logger;
    private const int CloudRecallOnDataAccess = 0x00400000;
    private const int CloudRecallOnOpen = 0x00040000;

    private static readonly HashSet<string> LogExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log", ".etl", ".evtx", ".dmp", ".mdmp", ".hdmp", ".wer", ".trace", ".xlog", ".blg"
    };

    private static readonly HashSet<string> SafeLogDeleteExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".log", ".etl", ".dmp", ".mdmp", ".hdmp", ".wer", ".trace", ".xlog"
    };

    private static readonly HashSet<string> JunkSafeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tmp", ".temp", ".~tmp", ".dmp", ".mdmp", ".hdmp", ".wer", ".chk"
    };

    private static readonly HashSet<string> SkipTraversalDirNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System Volume Information", "$WinREAgent", "Recovery", "WinSxS",
        "node_modules", ".git", ".hg", ".svn"
    };

    private static readonly Regex RotatedLogRegex = new(@"\.log\.\d+($|\.)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TxtLogNameRegex = new(@"(log|debug|error|err|crash|trace|diag)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public DeepDriveScannerService(WsocLogger logger)
    {
        _logger = logger;
    }

    public Task<DeepDriveScanResult> ScanAllDrivesAsync(
        IReadOnlyList<string>? overrideRoots = null,
        IProgress<TaskProgressReport>? progress = null,
        CancellationToken ct = default)
        => Task.Run(() => RunScanCore(overrideRoots, progress, ct), ct);

    public (int DeletedCount, double FreedMb, int SkippedCount) CleanSelectedJunk(
        IEnumerable<DeepJunkItem> items,
        bool dryRun)
    {
        int deleted = 0, skipped = 0;
        long bytes = 0;
        var cutoff = DateTime.Now.AddHours(-1);

        foreach (var item in items)
        {
            if (!item.IsSafeToClean || string.IsNullOrWhiteSpace(item.FullPath) || !File.Exists(item.FullPath))
            {
                skipped++;
                continue;
            }
            if (IsHardProtectedPath(item.FullPath, _logger.WorkspaceDir) || IsPersonalUserFolder(item.FullPath))
            {
                skipped++;
                continue;
            }
            try
            {
                var fi = new FileInfo(item.FullPath);
                if (IsReparseOrCloudPlaceholder(fi.Attributes) ||
                    PathSafetyGuard.IsProtectedFileName(fi.Name) ||
                    fi.LastWriteTime > cutoff)
                {
                    skipped++;
                    continue;
                }
                var len = fi.Length;
                if (!dryRun) fi.Delete();
                bytes += len;
                deleted++;
            }
            catch
            {
                skipped++;
            }
        }

        var mb = Math.Round(bytes / (1024d * 1024d), 2);
        _logger.Log(dryRun ? LogLevel.DryRun : LogLevel.Ok, "DEEPSCAN",
            $"{(dryRun ? "Would clean" : "Cleaned")} {deleted} deep-scan junk file(s) ({mb:N2} MB, {skipped} protected/locked/recent skipped).");
        return (deleted, mb, skipped);
    }

    public static async Task<string> ExportDeepScanCsvAsync(
        DeepDriveScanResult scan,
        string outputPath,
        CancellationToken ct = default)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Kind,CategoryOrApp,FileName,DriveOrScope,SizeMb,LastModified,Safety,ReasonOrInfo,FullPath");
        foreach (var l in scan.AllAppAndOsLogs)
        {
            sb.AppendLine($"Log,\"{Esc(l.SourceApp)}\",\"{Esc(l.FileName)}\",\"{Esc(GetDriveRoot(l.FullPath))}\",{l.SizeMb:F2},{l.LastModified:yyyy-MM-dd HH:mm},{(l.IsSafeToClean ? "SAFE" : "PROTECTED/REVIEW")},\"App/OS Log\",\"{Esc(l.FullPath)}\"");
        }
        foreach (var j in scan.JunkCandidates)
        {
            sb.AppendLine($"Junk,\"{Esc(j.Category)}\",\"{Esc(j.FileName)}\",\"{Esc(j.DriveRoot)}\",{j.SizeMb:F2},{j.LastModified:yyyy-MM-dd HH:mm},{j.SafetyTier},\"{Esc(j.Reason)}\",\"{Esc(j.FullPath)}\"");
        }
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(outputPath, sb.ToString(), Encoding.UTF8, ct).ConfigureAwait(false);
        return outputPath;
    }

    public static IReadOnlyList<InstalledAppEntry> EnumerateInstalledApps()
    {
        var apps = new List<InstalledAppEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var roots = new (RegistryKey Root, string Path)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        foreach (var (root, subPath) in roots)
        {
            try
            {
                using var baseKey = root.OpenSubKey(subPath, writable: false);
                if (baseKey is null) continue;
                foreach (var keyName in baseKey.GetSubKeyNames())
                {
                    try
                    {
                        using var sub = baseKey.OpenSubKey(keyName, writable: false);
                        if (sub is null) continue;
                        var name = sub.GetValue("DisplayName")?.ToString()?.Trim();
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        var loc = sub.GetValue("InstallLocation")?.ToString()?.Trim().Trim('"').TrimEnd('\\') ?? "";
                        var pub = sub.GetValue("Publisher")?.ToString()?.Trim() ?? "";
                        if (!seen.Add($"{name}|{loc}")) continue;
                        apps.Add(new InstalledAppEntry(name, pub, loc));
                    }
                    catch { }
                }
            }
            catch { }
        }

        // Order longest InstallLocation first for accurate prefix matching
        return apps
            .OrderByDescending(a => a.InstallLocation.Length)
            .ThenBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private DeepDriveScanResult RunScanCore(
        IReadOnlyList<string>? overrideRoots,
        IProgress<TaskProgressReport>? progress,
        CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        _logger.Section("DEEPSCAN", "Starting Full All-Drives Deep Scan (Uncapped Logs & Unnecessary Junk)");

        progress?.Report(new TaskProgressReport(2, "Indexing installed Windows software & application paths..."));
        var installedApps = EnumerateInstalledApps();
        var appsWithLoc = installedApps
            .Where(a => a.InstallLocation.Length >= 4 && Directory.Exists(a.InstallLocation))
            .ToList();

        var driveRoots = overrideRoots is { Count: > 0 }
            ? overrideRoots.Where(Directory.Exists).Select(r => Path.GetFullPath(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
                .Select(d => d.Name)
                .ToList();

        var logs = new List<DiskLogFileInfo>();
        var junk = new List<DeepJunkItem>();
        var seenLogs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenJunk = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        long dirsScanned = 0;
        long filesInspected = 0;
        long inaccessible = 0;
        long reparseCloudSkipped = 0;
        var cancelled = false;
        var now = DateTime.Now;
        var oneHourAgo = now.AddHours(-1);
        var oneDayAgo = now.AddHours(-24);
        var sevenDaysAgo = now.AddDays(-7);
        var lastReportMs = 0L;

        var dirEnumOpts = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            ReturnSpecialDirectories = false,
            RecurseSubdirectories = false,
            AttributesToSkip = 0 // we check ReparsePoint/Offline explicitly so we count them honestly
        };

        for (var dIdx = 0; dIdx < driveRoots.Count; dIdx++)
        {
            var root = driveRoots[dIdx];
            var driveLabel = root.TrimEnd('\\');

            // Detect known Windows Upgrade / extracted vendor installer leftover folders (advisory REVIEW only!)
            if (overrideRoots is null)
                ProbeUpgradeLeftoverFolders(root, junk, seenJunk, ref reparseCloudSkipped);

            var stack = new Stack<string>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                if (ct.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                var currentDir = stack.Pop();
                dirsScanned++;

                // Report progress every ~200 ms so UI stays crisp at 60 FPS
                var ms = sw.ElapsedMilliseconds;
                if (progress is not null && ms - lastReportMs >= 200)
                {
                    lastReportMs = ms;
                    var intraDrive = 1.0 - (1.0 / (1.0 + (dirsScanned / 45000.0)));
                    var overall = ((dIdx + Math.Clamp(intraDrive, 0.05, 0.96)) / Math.Max(1, driveRoots.Count));
                    var pct = Math.Clamp((int)Math.Round(overall * 88) + 6, 6, 94);
                    progress.Report(new TaskProgressReport(
                        pct,
                        $"[{driveLabel}] {dirsScanned:N0} dirs • {filesInspected:N0} files • {logs.Count:N0} logs • {junk.Count:N0} junk  —  {ShortenPath(currentDir)}"));
                }

                IEnumerable<FileSystemInfo> entries;
                try
                {
                    entries = new DirectoryInfo(currentDir).EnumerateFileSystemInfos("*", dirEnumOpts);
                }
                catch
                {
                    inaccessible++;
                    continue;
                }

                var dirLower = currentDir.ToLowerInvariant();
                var isPersonal = IsPersonalUserFolder(currentDir);
                var isHardProt = IsHardProtectedPath(currentDir, _logger.WorkspaceDir);
                var isTempOrCache = IsTempOrCachePath(dirLower);
                var isLogsFolder = dirLower.Contains(@"\logs\") || dirLower.EndsWith(@"\logs") ||
                                   dirLower.Contains(@"\log\") || dirLower.EndsWith(@"\log");

                try
                {
                    foreach (var entry in entries)
                    {
                        if (ct.IsCancellationRequested) { cancelled = true; break; }

                        FileAttributes attrs;
                        try { attrs = entry.Attributes; }
                        catch { inaccessible++; continue; }

                        if (IsReparseOrCloudPlaceholder(attrs))
                        {
                            reparseCloudSkipped++;
                            continue;
                        }

                        if (entry is DirectoryInfo subDir)
                        {
                            if (SkipTraversalDirNames.Contains(subDir.Name))
                            {
                                inaccessible++;
                                continue;
                            }
                            if (subDir.FullName.Contains(@"\WSOC\Backups", StringComparison.OrdinalIgnoreCase))
                            {
                                inaccessible++;
                                continue;
                            }
                            stack.Push(subDir.FullName);
                            continue;
                        }

                        if (entry is not FileInfo fi) continue;
                        filesInspected++;

                        var ext = fi.Extension;
                        var name = fi.Name;
                        var full = fi.FullName;

                        long len;
                        DateTime mtime;
                        try
                        {
                            len = fi.Length;
                            mtime = fi.LastWriteTime;
                        }
                        catch
                        {
                            inaccessible++;
                            continue;
                        }

                        var sizeMb = Math.Round(len / (1024d * 1024d), 3);

                        // 1. LOG FILE DETECTION (every Windows log + every installed app log!)
                        var isLog = LogExtensions.Contains(ext)
                                    || RotatedLogRegex.IsMatch(name)
                                    || (isLogsFolder && ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) && TxtLogNameRegex.IsMatch(name));

                        if (isLog && len > 0 && seenLogs.Add(full))
                        {
                            var appName = ResolveAppOrOsSource(full, appsWithLoc);
                            var safeLog = !isHardProt
                                          && !isPersonal
                                          && !ext.Equals(".evtx", StringComparison.OrdinalIgnoreCase)
                                          && (SafeLogDeleteExtensions.Contains(ext) || RotatedLogRegex.IsMatch(name))
                                          && !PathSafetyGuard.IsProtectedFileName(name)
                                          && !IsSystemLogsProtectedFile(full)
                                          && !IsInsideProgramFiles(dirLower)
                                          && mtime <= oneHourAgo;
                            logs.Add(new DiskLogFileInfo(name, appName, full, Math.Round(len / (1024d * 1024d), 2), mtime, safeLog));
                        }

                        // 2. HIGH-ACCURACY UNNECESSARY JUNK DETECTION
                        if (isPersonal || PathSafetyGuard.IsProtectedFileName(name)) continue;

                        if (len >= 1024 && !isHardProt && seenJunk.Add(full))
                        {
                            // A. Safe Crash Dumps & WER anywhere outside protected/personal paths (>24h old)
                            if (ext is ".dmp" or ".mdmp" or ".hdmp" or ".wer" && mtime <= oneDayAgo)
                            {
                                junk.Add(new DeepJunkItem("Crash Dump / WER", name, full, driveLabel, sizeMb, mtime, "SAFE", true,
                                    "Orphaned crash dump older than 24 hours."));
                            }
                            // B. Safe Temp/Cache leftover junk (*.tmp, *.temp, *.bak, *.old, *.chk) inside Temp/Cache dirs (>24h)
                            else if (isTempOrCache && (JunkSafeExtensions.Contains(ext) || ext.Equals(".bak", StringComparison.OrdinalIgnoreCase) || ext.Equals(".old", StringComparison.OrdinalIgnoreCase)) && mtime <= oneDayAgo)
                            {
                                junk.Add(new DeepJunkItem("Temp / Cache Leftover", name, full, driveLabel, sizeMb, mtime, "SAFE", true,
                                    "Stale disposable temp/cache file (>24h old)."));
                            }
                            // C. Safe *.tmp / *.temp / *.chk files outside Program Files & Windows (>24h)
                            else if ((ext.Equals(".tmp", StringComparison.OrdinalIgnoreCase) || ext.Equals(".temp", StringComparison.OrdinalIgnoreCase) || ext.Equals(".chk", StringComparison.OrdinalIgnoreCase))
                                     && !IsInsideProgramFiles(dirLower) && !IsInsideWindows(dirLower) && mtime <= oneDayAgo)
                            {
                                junk.Add(new DeepJunkItem("Stale Temp File", name, full, driveLabel, sizeMb, mtime, "SAFE", true,
                                    "Orphaned temporary file outside OS/Program Files (>24h old)."));
                            }
                            // D. Advisory REVIEW only: large stale .bak / .old files (>7 days, >= 1 MB) outside OS/Program Files
                            else if ((ext.Equals(".bak", StringComparison.OrdinalIgnoreCase) || ext.Equals(".old", StringComparison.OrdinalIgnoreCase))
                                     && len >= 1_048_576 && !IsInsideProgramFiles(dirLower) && !IsInsideWindows(dirLower) && mtime <= sevenDaysAgo)
                            {
                                junk.Add(new DeepJunkItem("Backup / Old File (Review)", name, full, driveLabel, sizeMb, mtime, "REVIEW", false,
                                    "Older backup/archive file (>=1 MB, >7d) — verify before deleting."));
                            }
                        }
                    }
                }
                catch
                {
                    inaccessible++;
                }
            }

            if (cancelled) break;
        }

        sw.Stop();
        var sortedLogs = logs.OrderByDescending(l => l.SizeMb).ThenBy(l => l.SourceApp, StringComparer.OrdinalIgnoreCase).ToList();
        var sortedJunk = junk.OrderByDescending(j => j.IsSafeToClean).ThenByDescending(j => j.SizeMb).ToList();

        var result = new DeepDriveScanResult(
            DrivesScanned: driveRoots,
            DirectoriesScanned: dirsScanned,
            FilesInspected: filesInspected,
            InaccessibleOrSkipped: inaccessible,
            ReparseOrCloudSkipped: reparseCloudSkipped,
            InstalledApps: installedApps,
            AllAppAndOsLogs: sortedLogs,
            JunkCandidates: sortedJunk,
            TotalLogsMb: Math.Round(sortedLogs.Sum(l => l.SizeMb), 2),
            TotalSafeLogsMb: Math.Round(sortedLogs.Where(l => l.IsSafeToClean).Sum(l => l.SizeMb), 2),
            TotalSafeJunkMb: Math.Round(sortedJunk.Where(j => j.IsSafeToClean).Sum(j => j.SizeMb), 2),
            TotalReviewJunkMb: Math.Round(sortedJunk.Where(j => !j.IsSafeToClean).Sum(j => j.SizeMb), 2),
            DistinctAppsWithLogs: sortedLogs.Select(l => l.SourceApp).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            Duration: sw.Elapsed,
            ScannedAt: DateTime.Now,
            WasCancelled: cancelled);

        progress?.Report(new TaskProgressReport(100,
            cancelled
                ? $"Scan cancelled — partial results: {sortedLogs.Count:N0} logs, {sortedJunk.Count:N0} junk items."
                : $"Deep scan complete in {TimeEstimateHelper.FormatDuration(sw.Elapsed)}: {dirsScanned:N0} dirs, {filesInspected:N0} files, {sortedLogs.Count:N0} logs, {sortedJunk.Count:N0} junk items."));

        _logger.Ok("DEEPSCAN",
            $"Drives=[{string.Join(", ", driveRoots)}] Dirs={dirsScanned:N0} Files={filesInspected:N0} " +
            $"Logs={sortedLogs.Count:N0} ({result.TotalLogsMb:N1} MB across {result.DistinctAppsWithLogs} apps/OS) " +
            $"JunkSafe={result.TotalSafeJunkMb:N1} MB JunkReview={result.TotalReviewJunkMb:N1} MB Skipped/ACL={inaccessible:N0} Reparse/Cloud={reparseCloudSkipped:N0} Time={sw.Elapsed.TotalSeconds:N1}s");

        return result;
    }

    private static void ProbeUpgradeLeftoverFolders(string driveRoot, List<DeepJunkItem> junk, HashSet<string> seen, ref long reparseSkipped)
    {
        var candidates = new (string Rel, string Label, string Reason)[]
        {
            ("Windows.old", "Windows Upgrade Leftover", "Previous Windows installation — remove safely via Disk Cleanup / Storage Sense only if no rollback needed."),
            ("$WINDOWS.~BT", "Windows Setup Temp", "Windows feature update staging folder — safe to review/remove if no update is in progress."),
            ("$Windows.~WS", "Windows Setup Staging", "Windows setup download folder — review before removing."),
            (@"ESD\Windows", "Windows ISO Extraction", "Extracted Windows installation media — review before removing."),
            ("AMD", "AMD Driver Extraction", "Often holds extracted GPU installer packages — verify it is not an active app folder."),
            ("NVIDIA", "NVIDIA Driver Extraction", "Often holds extracted GPU installer packages — verify before removing."),
            ("Intel", "Intel Driver Extraction", "Often holds extracted driver setup packages — verify before removing.")
        };

        foreach (var (rel, label, reason) in candidates)
        {
            var full = Path.Combine(driveRoot, rel);
            if (!Directory.Exists(full) || !seen.Add(full)) continue;
            try
            {
                var di = new DirectoryInfo(full);
                if (IsReparseOrCloudPlaceholder(di.Attributes)) { reparseSkipped++; continue; }
                long sum = 0;
                var filesCounted = 0;
                var stk = new Stack<string>();
                stk.Push(full);
                while (stk.Count > 0 && filesCounted < 20_000)
                {
                    var cur = stk.Pop();
                    try
                    {
                        foreach (var e in new DirectoryInfo(cur).EnumerateFileSystemInfos())
                        {
                            if (IsReparseOrCloudPlaceholder(e.Attributes)) continue;
                            if (e is DirectoryInfo sd) stk.Push(sd.FullName);
                            else if (e is FileInfo fi)
                            {
                                try { sum += fi.Length; filesCounted++; } catch { }
                            }
                        }
                    }
                    catch { }
                }
                if (sum < 10_485_760) continue; // ignore tiny <10 MB dirs
                junk.Add(new DeepJunkItem(label, rel, full, driveRoot.TrimEnd('\\'),
                    Math.Round(sum / (1024d * 1024d), 2), di.LastWriteTime, "REVIEW", false, reason));
            }
            catch { }
        }
    }

    private static string ResolveAppOrOsSource(string fullPath, IReadOnlyList<InstalledAppEntry> appsWithLoc)
    {
        var lower = fullPath.ToLowerInvariant();
        if (lower.Contains(@"\windows\system32\winevt\")) return "Windows Event Log (.evtx)";
        if (lower.Contains(@"\windows\logs\cbs\")) return "Windows CBS Servicing";
        if (lower.Contains(@"\windows\logs\dism\")) return "Windows DISM Servicing";
        if (lower.Contains(@"\windows\logs\")) return "Windows OS Logs";
        if (lower.Contains(@"\windows\panther\")) return "Windows Setup (Panther)";
        if (lower.Contains(@"\windows\minidump\") || lower.Contains(@"\windows\memory.dmp")) return "Windows Kernel Crash Dump";
        if (lower.Contains(@"\windows\livekernelreports\")) return "Windows LiveKernelReports";
        if (lower.Contains(@"\windows\inf\setupapi")) return "Windows Driver SetupAPI";
        if (lower.Contains(@"\windows\softwaredistribution\")) return "Windows Update";
        if (lower.Contains(@"\microsoft\windows defender\")) return "Windows Defender";
        if (lower.Contains(@"\microsoft\windows\wer\")) return "Windows Error Reporting (WER)";
        if (lower.Contains(@"\windows\temp\")) return "Windows Temp";

        // Longest exact InstallLocation match against Uninstall registry!
        foreach (var app in appsWithLoc)
        {
            if (fullPath.StartsWith(app.InstallLocation + "\\", StringComparison.OrdinalIgnoreCase))
                return app.DisplayName;
        }

        // Fallback: infer vendor/app folder from Program Files / ProgramData / AppData
        var parts = fullPath.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (parts[i].Equals("Local", StringComparison.OrdinalIgnoreCase) ||
                parts[i].Equals("Roaming", StringComparison.OrdinalIgnoreCase) ||
                parts[i].Equals("ProgramData", StringComparison.OrdinalIgnoreCase) ||
                parts[i].Equals("Program Files", StringComparison.OrdinalIgnoreCase) ||
                parts[i].Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < parts.Length - 1)
                {
                    var folder = parts[i + 1];
                    if (folder.Equals("Packages", StringComparison.OrdinalIgnoreCase) && i + 2 < parts.Length - 1)
                        return parts[i + 2].Split('_')[0];
                    if (folder.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) && i + 2 < parts.Length - 1)
                        return "Microsoft " + parts[i + 2];
                    return folder;
                }
            }
        }
        return parts.Length > 2 ? $"{parts[0]}\\{parts[1]}" : "System / Other";
    }

    public static bool IsReparseOrCloudPlaceholder(FileAttributes attrs)
    {
        if ((attrs & FileAttributes.ReparsePoint) != 0) return true;
        if ((attrs & FileAttributes.Offline) != 0) return true;
        var raw = (int)attrs;
        return (raw & CloudRecallOnDataAccess) != 0 || (raw & CloudRecallOnOpen) != 0;
    }

    public static bool IsHardProtectedPath(string path, string? wsocBaseDir)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;
        if (PathSafetyGuard.IsInsideWsocBase(path, wsocBaseDir)) return true;
        var l = path.TrimEnd('\\').ToLowerInvariant();
        static bool MatchDir(string s, string seg) => s.Contains(seg + "\\", StringComparison.Ordinal) || s.EndsWith(seg, StringComparison.Ordinal);
        return MatchDir(l, @"\microsoft\windows defender") ||
               MatchDir(l, @"\system32") ||
               MatchDir(l, @"\syswow64") ||
               MatchDir(l, @"\winsxs") ||
               MatchDir(l, @"\windows\servicing") ||
               MatchDir(l, @"\windows\boot") ||
               MatchDir(l, @"\windows\installer") ||
               MatchDir(l, @"\windows\panther") ||
               MatchDir(l, @"\system volume information");
    }

    private static bool IsSystemLogsProtectedFile(string fullPath)
    {
        var l = fullPath.ToLowerInvariant();
        return l.Contains(@"\windows\logs\cbs\cbs.log") ||
               l.Contains(@"\windows\logs\dism\dism.log") ||
               l.Contains(@"\windows\inf\setupapi");
    }

    public static bool IsPersonalUserFolder(string path)
    {
        var l = path.ToLowerInvariant();
        return l.Contains(@"\documents\") || l.EndsWith(@"\documents") ||
               l.Contains(@"\desktop\") || l.EndsWith(@"\desktop") ||
               l.Contains(@"\downloads\") || l.EndsWith(@"\downloads") ||
               l.Contains(@"\pictures\") || l.EndsWith(@"\pictures") ||
               l.Contains(@"\videos\") || l.EndsWith(@"\videos") ||
               l.Contains(@"\music\") || l.EndsWith(@"\music") ||
               l.Contains(@"\onedrive\") || l.EndsWith(@"\onedrive") ||
               l.Contains(@"\onedrive -");
    }

    private static bool IsTempOrCachePath(string dirLower) =>
        dirLower.Contains(@"\temp\") || dirLower.EndsWith(@"\temp") ||
        dirLower.Contains(@"\tmp\") || dirLower.EndsWith(@"\tmp") ||
        dirLower.Contains(@"\cache\") || dirLower.EndsWith(@"\cache") ||
        dirLower.Contains(@"\caches\") || dirLower.EndsWith(@"\caches") ||
        dirLower.Contains(@"\code cache\") || dirLower.Contains(@"\gpucache\") ||
        dirLower.Contains(@"\inetcache\") || dirLower.Contains(@"\crashdumps\");

    private static bool IsInsideProgramFiles(string dirLower) =>
        dirLower.Contains(@"\program files\") || dirLower.Contains(@"\program files (x86)\");

    private static bool IsInsideWindows(string dirLower)
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\').ToLowerInvariant();
        return dirLower.StartsWith(win + "\\", StringComparison.Ordinal) || dirLower.Equals(win, StringComparison.Ordinal);
    }

    private static string GetDriveRoot(string fullPath) =>
        fullPath.Length >= 3 ? fullPath[..3] : fullPath;

    private static string ShortenPath(string p) =>
        p.Length > 68 ? "..." + p[^65..] : p;

    private static string Esc(string s) => (s ?? "").Replace("\"", "\"\"");
}
