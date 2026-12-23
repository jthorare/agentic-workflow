using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether an agent works in a worktree, from the collector's last look at the live sessions (issue 5849). The process scan of a removal reads '/proc', so on macOS it finds nobody.</summary>
/// <param name="sessions">The collector's snapshot.</param>
/// <param name="folders">Resolves a folder's real path: a process reports the real one.</param>
internal sealed class WorktreeAgents(ISessionSnapshot sessions, IRepoScanTree folders)
{
    /// <summary>Why the tree counts as in use.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <returns>The reason, or null when no agent works in it. Before the collector's first look nobody knows, so that is a reason too.</returns>
    internal string? In(string path)
    {
        if (sessions.Current is not { } seen)
        {
            return $"Sindri has just started and has not looked for agents in {path} yet";
        }

        var root = Real(path);
        var working = seen.Sessions.FirstOrDefault(s => s.Cwd is { } cwd && (Real(cwd) + "/").StartsWith(root + "/", StringComparison.Ordinal));
        return working is null ? null : $"the agent {working.Ref} still works in {path}";
    }

    private string Real(string path) => (folders.Real(path) ?? path).TrimEnd('/');
}
