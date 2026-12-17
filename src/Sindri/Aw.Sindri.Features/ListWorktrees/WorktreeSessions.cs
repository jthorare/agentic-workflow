using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>Which live session works in a worktree (issue 5042): the one whose working folder is the worktree or a folder below it.</summary>
internal static class WorktreeSessions
{
    /// <summary>The session of a worktree.</summary>
    /// <param name="live">The live sessions of the collector's last pass.</param>
    /// <param name="path">The worktree's absolute path.</param>
    /// <returns>The ref ('&lt;provider&gt;/&lt;id&gt;') of the session that started last among the ones inside the worktree (the smaller ref on a tie); null when none is inside.</returns>
    internal static string? In(IReadOnlyList<ObservedSession> live, string path)
    {
        var root = path.TrimEnd('/');
        if (root.Length == 0)
        {
            return null;
        }

        return live.Where(s => s.Cwd is { } cwd && Inside(cwd, root))
            .OrderByDescending(static s => s.StartedAt ?? DateTimeOffset.MinValue).ThenBy(static s => s.Ref.ToString(), StringComparer.Ordinal)
            .Select(static s => s.Ref.ToString()).FirstOrDefault();
    }

    private static bool Inside(string cwd, string root) =>
        cwd.StartsWith(root, StringComparison.Ordinal) && (cwd.Length == root.Length || cwd[root.Length] == '/');
}
