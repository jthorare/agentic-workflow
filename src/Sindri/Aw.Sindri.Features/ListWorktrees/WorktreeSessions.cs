using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>Which live session works in which worktree (issue 5042): the one whose working folder is the worktree or a folder below it.</summary>
internal static class WorktreeSessions
{
    /// <summary>The session of each worktree that has one. A session counts for one worktree only: the deepest that holds its folder, so a session in a tree made inside another tree isn't the outer one's.</summary>
    /// <param name="live">The live sessions of the collector's last pass.</param>
    /// <param name="paths">The absolute paths of the listed worktrees.</param>
    /// <returns>By worktree path, the ref ('&lt;provider&gt;/&lt;id&gt;') of the session that started last in it (the smaller ref on a tie).</returns>
    internal static Dictionary<string, string> Of(IReadOnlyList<ObservedSession> live, IReadOnlyList<string> paths)
    {
        var sessions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var session in live.OrderByDescending(static s => s.StartedAt ?? DateTimeOffset.MinValue).ThenBy(static s => s.Ref.ToString(), StringComparer.Ordinal))
        {
            if (session.Cwd is { } cwd && paths.Where(p => Inside(cwd, p.TrimEnd('/'))).MaxBy(static p => p.Length) is { } path)
            {
                _ = sessions.TryAdd(path, session.Ref.ToString());
            }
        }

        return sessions;
    }

    private static bool Inside(string cwd, string root) =>
        root.Length > 0 && cwd.StartsWith(root, StringComparison.Ordinal) && (cwd.Length == root.Length || cwd[root.Length] == '/');
}
