using System.Globalization;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>Finds a process that works in a worktree on macOS, which has no /proc: one lsof call reads the working folder of every process of this user.</summary>
/// <param name="tools">Runs lsof.</param>
internal sealed class MacWorktreeHolders(IMacTools tools)
{
    private const string Lsof = "/usr/sbin/lsof";

    /// <summary>The process that works in the tree.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>Its description, or null when none does. When lsof gave no answer, or left out a folder, that is a holder: nobody knows who works there.</returns>
    internal string? In(string path, CancellationToken cancellationToken)
    {
        var uid = OwnUid.Read().ToString(CultureInfo.InvariantCulture);
        var output = tools.Run(Lsof, ["-nP", "-w", "-a", "-u", uid, "-d", "cwd", "-F", "pn"], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(output))
        {
            return "a process that Sindri can't see (lsof did not answer)";
        }

        // why any letter case: the disk does not tell 'Repo' from 'repo', and a wrong match only keeps a tree
        var root = RealPath.Normal(path) + "/";
        var folders = Folders(output);
        var inside = folders.Find(f => f.Folder is not null && (f.Folder + "/").StartsWith(root, StringComparison.OrdinalIgnoreCase));
        return inside is { Pid: { } holder } ? "process " + holder
            : folders.Find(static f => f.Folder is null) is { Pid: { } hidden } ? $"process {hidden}, whose folder Sindri can't read, may be the one that"
            : null;
    }

    // lsof -F prints a field a line: 'p<pid>' starts a process and 'n<path>' names its folder
    private static List<(string? Pid, string? Folder)> Folders(string output)
    {
        var found = new List<(string? Pid, string? Folder)>();
        foreach (var line in output.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line[0] == 'p')
            {
                found.Add((line[1..], null));
            }
            else if (found.Count > 0 && line.StartsWith("n/", StringComparison.Ordinal))
            {
                found[^1] = (found[^1].Pid, line[1..]);
            }
        }

        return found;
    }
}
