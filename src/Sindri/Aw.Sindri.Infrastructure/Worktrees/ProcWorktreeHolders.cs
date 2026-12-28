namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>Who works in a worktree on Linux: the working folder of every process in /proc that can be read.</summary>
internal static class ProcWorktreeHolders
{
    /// <summary>A process whose working folder is the tree or below it.</summary>
    /// <param name="path">The worktree.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The first such process, or null.</returns>
    internal static string? HeldBy(string path, CancellationToken cancellationToken)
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
