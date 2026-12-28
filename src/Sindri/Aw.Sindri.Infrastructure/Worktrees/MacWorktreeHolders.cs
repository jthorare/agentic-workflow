using System.Globalization;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Who works in a worktree on macOS (issue 6956), where there is no /proc: one lsof call lists the working folder of every process of this user. A look that fails, or that shows no folder at all (it would
/// show at least this process's), answers <see cref="WorktreeHolders.Unknown"/>. lsof prints real paths, so the tree's links are resolved first; letter case is ignored, as the usual macOS volume does.
/// </summary>
/// <param name="tools">Runs lsof.</param>
/// <param name="ownUid">The uid whose processes are read.</param>
internal sealed class MacWorktreeHolders(IMacTools tools, int ownUid)
{
    /// <summary>A process whose working folder is the tree or below it.</summary>
    /// <param name="path">The worktree.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>The first such process, null when there is none, or <see cref="WorktreeHolders.Unknown"/>.</returns>
    internal string? HeldBy(string path, CancellationToken cancellationToken)
    {
        var real = RealPath.Of(path);
        var output = tools.Run(MacProcessTable.Lsof, ["-w", "-a", "-u", ownUid.ToString(CultureInfo.InvariantCulture), "-d", "cwd", "-F", "pcn"], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var processes = output is null ? [] : MacLsof.WorkingFolders(output);
        if (real is null || processes.Count == 0)
        {
            return WorktreeHolders.Unknown;
        }

        var tree = Path.TrimEndingDirectorySeparator(real);
        return processes.FirstOrDefault(p => IsInside(p.Folder, tree)) is { } found
            ? string.Create(CultureInfo.InvariantCulture, $"process {found.Pid} ({found.Command})")
            : null;
    }

    private static bool IsInside(string folder, string tree) =>
        string.Equals(folder, tree, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(tree + "/", StringComparison.OrdinalIgnoreCase);
}
