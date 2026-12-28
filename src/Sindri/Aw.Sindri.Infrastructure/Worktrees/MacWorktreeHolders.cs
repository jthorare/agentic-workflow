using System.Globalization;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Locks;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>
/// Who works in a worktree on macOS (issue 6956), where there is no /proc: one lsof call lists the working folder of every process of this user. Folders are compared by device and inode, the tree
/// against each folder and its parents, so another spelling of a path is the same folder. It answers <see cref="WorktreeHolders.Unknown"/> when the look fails, shows no process (it would show this one),
/// the tree can't be looked at, or a process's folder can't be read and no other process holds the tree; that process is then named.
/// </summary>
/// <param name="tools">Runs lsof; a partial answer must count as none.</param>
/// <param name="ownUid">The uid whose processes are read.</param>
internal sealed class MacWorktreeHolders(IMacTools tools, int ownUid)
{
    /// <summary>A process whose working folder is the tree or below it.</summary>
    /// <param name="path">The worktree.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>The first such process, null when there is none, or a text that starts with <see cref="WorktreeHolders.Unknown"/>.</returns>
    internal string? HeldBy(string path, CancellationToken cancellationToken)
    {
        var output = tools.Run(MacProcessTable.Lsof, ["-w", "-a", "-u", ownUid.ToString(CultureInfo.InvariantCulture), "-d", "cwd", "-F", "pcn"], cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var processes = output is null ? [] : MacLsof.WorkingFolders(output);
        if (processes.Count == 0)
        {
            return WorktreeHolders.Unknown;
        }

        if (Libc.Identity(path, out var gone) is not { } tree)
        {
            return gone ? null : WorktreeHolders.Unknown;   // nobody works in a folder that is gone
        }

        if (processes.FirstOrDefault(p => p.Folder is { } folder && IsInside(folder, tree)) is { } found)
        {
            return string.Create(CultureInfo.InvariantCulture, $"process {found.Pid} ({found.Command})");
        }

        return processes.FirstOrDefault(static p => p.Folder is null) is { } unread
            ? string.Create(CultureInfo.InvariantCulture, $"{WorktreeHolders.Unknown} (it can't read the folder of process {unread.Pid} ({unread.Command}))")
            : null;
    }

    // why the climb: a process below the tree holds it too, and a deleted folder has no identity of its own
    private static bool IsInside(string folder, (int Device, ulong Inode) tree)
    {
        for (var at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            if (Libc.Identity(at, out _) == tree)
            {
                return true;
            }
        }

        return false;
    }
}
