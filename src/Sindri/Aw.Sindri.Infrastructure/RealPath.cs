namespace Aw.Sindri.Infrastructure;

/// <summary>
/// Resolves every symbolic link along a path, like realpath(3), so a home reached through a link (macOS's /var is
/// /private/var) is judged where it really is. Parts that don't exist yet are kept as written. '~' and '~/…' expand to
/// the user's home first (profile repo entries are written that way). Used by the prover-home rule and the repo locator.
/// </summary>
internal static class RealPath
{
    private const int MaxLinks = 40;

    /// <summary>The path with every link resolved, or null when the links loop or can't be read.</summary>
    internal static string? Of(string path)
    {
        try
        {
            return Resolve(Path.GetFullPath(Expanded(path)), MaxLinks);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Canonical path for equality comparisons: links resolved when readable, else full path, with no trailing separator.</summary>
    internal static string Normal(string path) => Path.TrimEndingDirectorySeparator(Of(path) ?? Path.GetFullPath(path));

    private static string Expanded(string path) =>
        path == "~" || path.StartsWith("~/", StringComparison.Ordinal)
            ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..]
            : path;

    // why: one part at a time, and '..' only after the links before it, because that is the order the system follows a path in
    private static string? Resolve(string full, int budget)
    {
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var current = root;
        var left = new Stack<string>(Parts(full[root.Length..]));
        while (left.TryPop(out var part))
        {
            if (string.Equals(part, "..", StringComparison.Ordinal))
            {
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }

            var next = Path.Combine(current, part);
            if (new FileInfo(next).LinkTarget is not { } target)
            {
                current = next;
                continue;
            }

            if (budget-- == 0)
            {
                return null;
            }

            var start = Path.GetPathRoot(target) ?? string.Empty;
            current = start.Length > 0 ? start : current;
            Array.ForEach(Parts(target[start.Length..]), left.Push);
        }

        return current;
    }

    // last part first, the order a stack gives back; "." names no place of its own
    private static string[] Parts(string path) => [.. path.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Where(static part => !string.Equals(part, ".", StringComparison.Ordinal)).Reverse()];
}
