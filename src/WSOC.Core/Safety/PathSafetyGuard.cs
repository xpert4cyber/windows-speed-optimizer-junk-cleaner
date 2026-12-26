namespace Wsoc.Core.Safety;

/// <summary>
/// Hardened path safety guard enforcing WSOC's protected-root deny list,
/// NTFS ReparsePoint/junction exclusion, and WSOC workspace self-protection.
/// </summary>
public static class PathSafetyGuard
{
    private static readonly Lazy<HashSet<string>> ProtectedRoots = new(BuildProtectedRoots);

    private static HashSet<string> BuildProtectedRoots()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            try
            {
                var full = Path.GetFullPath(p).TrimEnd('\\');
                if (!string.IsNullOrWhiteSpace(full))
                    set.Add(full);
            }
            catch
            {
                // Ignore malformed environment entries
            }
        }

        var sysDrive = Environment.GetEnvironmentVariable("SystemDrive") ?? "C:";
        var sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        Add(sysDrive + "\\");
        Add(sysRoot);
        Add(Path.Combine(sysRoot, "System32"));
        Add(Path.Combine(sysRoot, "SysWOW64"));
        Add(Path.Combine(sysRoot, "WinSxS"));
        Add(Path.Combine(sysRoot, "Boot"));
        Add(Path.Combine(sysRoot, "Installer"));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86));
        Add(Path.Combine(sysDrive + "\\", "Users"));
        Add(userProfile);
        Add(Path.Combine(userProfile, "Downloads"));
        Add(Path.Combine(userProfile, "Documents"));
        Add(Path.Combine(userProfile, "Desktop"));
        Add(Path.Combine(userProfile, "Pictures"));
        Add(Path.Combine(userProfile, "Videos"));
        Add(Path.Combine(userProfile, "Music"));
        Add(Path.Combine(userProfile, "OneDrive"));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));

        return set;
    }

    public static bool IsProtectedRoot(string path, string? wsocBaseDir = null)
    {
        if (string.IsNullOrWhiteSpace(path)) return true;

        string normalized;
        try
        {
            normalized = Path.GetFullPath(path).TrimEnd('\\');
        }
        catch
        {
            return true;
        }

        // Refuse drive roots like "C:", "C:\", "D:\"
        if (normalized.Length <= 3) return true;

        if (ProtectedRoots.Value.Contains(normalized)) return true;

        // Protect Downloads/Documents/Desktop/etc. even if passed as a direct parent
        if (IsInsideWsocBase(normalized, wsocBaseDir)) return true;

        // Guard critical OS subtrees from direct cleaning
        var sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
        var sys32 = Path.Combine(sysRoot, "System32");
        var winsxs = Path.Combine(sysRoot, "WinSxS");
        if (IsSubPathOf(normalized, sys32) || IsSubPathOf(normalized, winsxs))
            return true;

        return false;
    }

    public static bool IsInsideWsocBase(string path, string? wsocBaseDir)
    {
        if (string.IsNullOrWhiteSpace(wsocBaseDir) || string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            var fullPath = Path.GetFullPath(path).TrimEnd('\\');
            var fullBase = Path.GetFullPath(wsocBaseDir).TrimEnd('\\');
            return fullPath.Equals(fullBase, StringComparison.OrdinalIgnoreCase) ||
                   fullPath.StartsWith(fullBase + "\\", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsReparsePoint(FileSystemInfo info)
    {
        try
        {
            return (info.Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return true; // Fail closed
        }
    }

    public static bool IsProtectedFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return true;
        return fileName.Equals("container.dat", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("layout.ini", StringComparison.OrdinalIgnoreCase) ||
               fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase);
    }

    public static string SanitizeSafeFileName(string input, string fallback = "report")
    {
        if (string.IsNullOrWhiteSpace(input)) return fallback;
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(input.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
    }

    private static bool IsSubPathOf(string candidate, string parent)
    {
        if (string.IsNullOrWhiteSpace(parent)) return false;
        var normParent = parent.TrimEnd('\\');
        return candidate.Equals(normParent, StringComparison.OrdinalIgnoreCase) ||
               candidate.StartsWith(normParent + "\\", StringComparison.OrdinalIgnoreCase);
    }
}
