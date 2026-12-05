
using System.Text.RegularExpressions;

namespace Factory;

internal static partial class ProjectPaths
{
    [GeneratedRegex(@"\A(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³]|CONIN\$|CONOUT\$)(\.|\z)", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceName();

    public static string Normalize(string supplied, string stateRoot)
    {
        if (!Path.IsPathFullyQualified(supplied) || supplied.Length > 220 || supplied.Length < 4 ||
            supplied.Any(char.IsControl) || OperatingSystem.IsWindows() &&
            (!char.IsAsciiLetter(supplied[0]) || supplied[1] != ':' || supplied[2] is not ('/' or '\\')))
            throw InvalidPath();
        var parts = supplied[(Path.GetPathRoot(supplied)?.Length ?? 0)..].TrimEnd('/', '\\').Split('/', '\\');
        if (parts.Any(part => part is "." or ".." or "" || part.EndsWith(' ') || part.EndsWith('.') ||
            part.IndexOfAny([':', '<', '>', '"', '|', '?', '*']) >= 0 || DeviceName().IsMatch(part) || part.Equals(".git", StringComparison.OrdinalIgnoreCase)))
            throw InvalidPath();
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(supplied));
        if (IsInside(full, stateRoot) || IsInside(stateRoot, full))
            throw new PlanException("factory_state_path", "Choose a checkout outside the Factory state and managed worktrees.");
        CheckLinks(full);
        return full;
    }

    public static void CheckLinks(string path)
    {
        for (var part = new DirectoryInfo(path); part is not null; part = part.Parent)
        {
            FileAttributes attributes;
            try { attributes = File.GetAttributes(part.FullName); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { continue; }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new PlanException("project_path_contains_link", "Use a direct local path with no symbolic links, junctions or mounted directory aliases.");
            if ((attributes & FileAttributes.Directory) == 0)
                throw new PlanException("project_path_is_file", "Choose a directory; a file already occupies part of this path.");
        }
    }

    public static bool IsInside(string path, string parent)
    {
        var relative = Path.GetRelativePath(parent, path);
        return relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Path.IsPathRooted(relative);
    }

    private static PlanException InvalidPath() =>
        new("invalid_project_path", "Enter a direct, absolute local project directory without traversal, device names or UNC paths.");
}
