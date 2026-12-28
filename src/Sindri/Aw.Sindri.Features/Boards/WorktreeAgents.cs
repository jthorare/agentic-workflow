using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;

namespace Aw.Sindri.Features.Boards;

/// <summary>Whether an agent works in a worktree, from the collector's last look at the live sessions (issue 5849). A removal looks at the processes' folders too; this counts an agent whichever folder its process reports.</summary>
/// <param name="sessions">The collector's snapshot.</param>
/// <param name="folders">Resolves a folder's real path: a process reports the real one.</param>
/// <param name="clock">Tells how old the snapshot is.</param>
internal sealed class WorktreeAgents(ISessionSnapshot sessions, IRepoScanTree folders, TimeProvider clock)
{
    // why: the collector looks every few seconds; after a minute without a look it has stopped, and a session that started since is not in the snapshot
    private static readonly TimeSpan _fresh = TimeSpan.FromMinutes(1);

    /// <summary>Why the tree counts as in use.</summary>
    /// <param name="path">The worktree's folder.</param>
    /// <returns>The reason, or null when no agent works in it. Without a look in the last minute, or with one that may have missed an agent, nobody knows, so that is a reason too.</returns>
    internal string? In(string path)
    {
        if (sessions.Current is not { } seen || clock.GetUtcNow() - seen.ObservedAt > _fresh)
        {
            return $"Sindri has not looked for agents in {path} in the last minute";
        }

        if (Real(path) is not { } root)
        {
            return $"Sindri can't find where {path} really is, so it can't tell whether an agent works in it";
        }

        ObservedSession? unplaced = null;
        foreach (var session in seen.Sessions)
        {
            // why it counts: a listed agent has a folder, and this one's wasn't read. One that ended during the look is not listed by the next, so the tree is looked at again
            if (session.Cwd is not { } cwd)
            {
                unplaced ??= session;
                continue;
            }

            if (Holds(session, cwd, root, path) is { } reason)
            {
                return reason;
            }
        }

        // why last: an agent the look did find in the tree is the better reason
        return unplaced is not null ? $"Sindri can't read the folder of the agent {unplaced.Ref}, so it may be in {path}" : Hidden(seen, path);
    }

    // why an agent in this folder keeps the tree: it is in it, or nothing can say that it is not
    private string? Holds(ObservedSession session, string cwd, string root, string path)
    {
        if (Real(cwd) is not { } at)
        {
            return $"Sindri can't find where the folder {cwd} of the agent {session.Ref} really is, so it may be in {path}";
        }

        return IsInside(at, root.TrimEnd('/')) switch
        {
            true => $"the agent {session.Ref} still works in {path}",
            false => null,
            null => $"Sindri can't compare the folder {cwd} of the agent {session.Ref} with {path}, so it may be in it",
        };
    }

    // why the second look: one folder has more than one spelling (letter case, the form of an accent, a macOS firmlink), which the text does not show
    private bool? IsInside(string folder, string root)
    {
        if ((folder + "/").StartsWith(root + "/", StringComparison.Ordinal))
        {
            return true;
        }

        bool? answer = false;
        for (var at = folder; at is not null; at = Path.GetDirectoryName(at))
        {
            var same = folders.Same(at, root);
            if (same == true)
            {
                return true;
            }

            answer = same is null ? null : answer;
        }

        return answer;
    }

    private static string? Hidden(SessionSnapshot seen, string path) =>
        seen.Problems.FirstOrDefault(CardAgentProof.Hides) is { } hidden
            ? $"Sindri can't tell whether an agent works in {path}: {hidden.Text} ({hidden.Source})"
            : null;

    // why the climb: a folder that is gone or can't be read has no real path of its own, and its written path never matches a tree's real one through a link.
    // The nearest folder above it that resolves gives the real start, and the rest is kept as written. Nothing resolves: null, and the tree stays.
    private string? Real(string path)
    {
        var folder = path.TrimEnd('/');
        for (var cut = folder.Length; cut > 0; cut = folder.LastIndexOf('/', cut - 1))
        {
            if (folders.Real(folder[..cut]) is { } above)
            {
                return above.TrimEnd('/') + folder[cut..];
            }
        }

        return folders.Real("/") is null ? null : folder;
    }
}
