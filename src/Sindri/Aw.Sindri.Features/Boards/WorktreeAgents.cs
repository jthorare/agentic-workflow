using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether an agent works in a worktree, from the collector's last look at the live sessions (issue 5849). The process scan of a removal reads '/proc', so on macOS it finds nobody.</summary>
/// <param name="sessions">The collector's snapshot.</param>
/// <param name="folders">Resolves a folder's real path: a process reports the real one.</param>
/// <param name="clock">Tells how old the snapshot is.</param>
internal sealed class WorktreeAgents(ISessionSnapshot sessions, IRepoScanTree folders, TimeProvider clock)
{
    // why: the collector looks every few seconds; after a minute without a look it has stopped, and a session that started since is not in the snapshot
    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(1);

    /// <summary>Why the tree counts as in use.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <returns>The reason, or null when no agent works in it. Without a look in the last minute nobody knows, so that is a reason too.</returns>
    internal string? In(string path)
    {
        if (sessions.Current is not { } seen || clock.GetUtcNow() - seen.ObservedAt > _fresh)
        {
            return $"Sindri has not looked for agents in {path} in the last minute";
        }

        var root = Real(path);
        var working = seen.Sessions.FirstOrDefault(s => s.Cwd is { } cwd && (Real(cwd) + "/").StartsWith(root + "/", StringComparison.Ordinal));
        return working is null ? null : $"the agent {working.Ref} still works in {path}";
    }

    private string Real(string path) => (folders.Real(path) ?? path).TrimEnd('/');
}
