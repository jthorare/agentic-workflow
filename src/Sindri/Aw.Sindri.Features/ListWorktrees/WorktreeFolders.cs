using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// The worktrees' folders with links resolved. The registry keeps a path as it was written, while git and a process report the real one, so under a linked worktree root the texts differ.
/// One instance serves one list call and resolves each path once.
/// </summary>
/// <param name="sessions">The collector's snapshot of the live sessions.</param>
/// <param name="tree">Resolves a folder's real path.</param>
/// <param name="removals">The trees a remove is deleting right now.</param>
/// <param name="kept">Why the cleanup of ended runs left a tree, or null when there is no cleanup.</param>
internal sealed class WorktreeFolders(ISessionSnapshot sessions, IRepoScanTree tree, WorktreeRemovals removals, EndedRunKept? kept = null)
{
    private readonly Dictionary<string, string> _real = new(StringComparer.Ordinal);

    /// <summary>The paths that count as tracked: each as it is registered and as it really is.</summary>
    /// <param name="tracked">The tracked worktrees.</param>
    /// <returns>The paths.</returns>
    internal HashSet<string> Tracked(IReadOnlyList<ManagedWorktree> tracked) =>
        tracked.Select(static w => w.Path).Concat(tracked.Select(w => Real(w.Path))).ToHashSet(StringComparer.Ordinal);

    /// <summary>The live session of each worktree that has one (<see cref="WorktreeSessions"/>), matched on real paths. A missing worktree has none.</summary>
    /// <param name="views">The listed worktrees.</param>
    /// <returns>The session's ref, by the path the worktree is listed under.</returns>
    internal Dictionary<string, string> Sessions(IReadOnlyList<WorktreeView> views)
    {
        var paths = views.Where(static v => !v.Missing).Select(static v => v.Path).Distinct(StringComparer.Ordinal).ToList();
        var live = (sessions.Current?.Sessions ?? []).Select(s => s.Cwd is { } cwd ? s with { Cwd = Real(cwd) } : s).ToList();
        var found = WorktreeSessions.Of(live, [.. paths.Select(Real).Distinct(StringComparer.Ordinal)]);
        return paths.Where(p => found.ContainsKey(Real(p))).ToDictionary(static p => p, p => found[Real(p)], StringComparer.Ordinal);
    }

    /// <summary>Why the cleanup of ended runs left the tree at a path, or null.</summary>
    /// <param name="path">The tree's real path.</param>
    /// <returns>The reason.</returns>
    internal string? Kept(string path) => kept?.For(path);

    /// <summary>Since when a remove of the tree runs (git is deleting it, issue 5497).</summary>
    /// <param name="view">The row.</param>
    /// <returns>The time, or null when no remove of it runs or nobody tracks it.</returns>
    internal DateTimeOffset? RemovingSince(WorktreeView view) => view.WorktreeId is { } id ? removals.Since(id) : null;

    /// <summary>The same for a tracked record, before its row is built.</summary>
    internal DateTimeOffset? RemovingSince(ManagedWorktree worktree) => removals.Since(WorktreeId.From(worktree.Ref));

    private string Real(string path)
    {
        if (!_real.TryGetValue(path, out var real))
        {
            real = Resolved(path);
            _real[path] = real;
        }

        return real;
    }

    // a folder that is gone still has a real folder above it (git goes on listing it there): the nearest one that exists, which is the worktree root's own parent when the repo's whole
    // folder under the root is gone (issue 5446); a path that can't be resolved keeps its own text
    private string Resolved(string path)
    {
        var folder = path.TrimEnd('/');
        if (folder.Length == 0)
        {
            return path;
        }

        if (tree.Real(folder) is { } real)
        {
            return real;
        }

        for (var cut = folder.LastIndexOf('/'); cut > 0; cut = folder.LastIndexOf('/', cut - 1))
        {
            if (tree.Real(folder[..cut]) is { } above)
            {
                return above.TrimEnd('/') + folder[cut..];
            }
        }

        return folder;
    }
}
