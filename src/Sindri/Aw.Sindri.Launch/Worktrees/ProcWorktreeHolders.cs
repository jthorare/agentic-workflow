namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>Finds a process that works in a worktree on Linux, from /proc.</summary>
internal static class ProcWorktreeHolders
{
    /// <summary>The process that works in the tree.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>Its description, or null when none is found.</returns>
    internal static string? In(string path, CancellationToken cancellationToken)
    {
        var prefix = Path.GetFullPath(path).TrimEnd('/');
        foreach (var process in Directory.EnumerateDirectories("/proc"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = Path.GetFileName(process);
            if (name.Length == 0 || !name.All(char.IsAsciiDigit))
            {
                continue;
            }

            var cwd = Cwd(process);
            if (cwd is not null && (string.Equals(cwd, prefix, StringComparison.Ordinal) || cwd.StartsWith(prefix + "/", StringComparison.Ordinal)))
            {
                return $"process {name} ({Comm(process)})";
            }
        }

        return null;
    }

    private static string? Cwd(string process)
    {
        try
        {
            return new DirectoryInfo(process + "/cwd").LinkTarget;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;   // boundary: another user's process, or one that just ended
        }
    }

    private static string Comm(string process)
    {
        try
        {
            return File.ReadAllText(process + "/comm").Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "?";   // boundary: the process ended between the two reads
        }
    }
}
