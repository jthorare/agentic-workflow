using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The collision radar's memory (#5511 PR 4): one <see cref="WorktreeScan"/> per active worktree and the Terraform roots of each repo. One per process, because the radar's service is scoped.
/// The launch check reads it too, so a launch starts no git call.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class WorktreeChangeCache
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, WorktreeScan> _scans = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlySet<string>> _roots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _skips = new(StringComparer.Ordinal);

    /// <summary>The scan of one worktree.</summary>
    /// <param name="worktree">The worktree id.</param>
    /// <returns>The scan, or null when the radar has none.</returns>
    public WorktreeScan? Get(string worktree)
    {
        lock (_gate)
        {
            return _scans.GetValueOrDefault(worktree);
        }
    }

    /// <summary>Stores a scan.</summary>
    /// <param name="scan">The scan.</param>
    public void Put(WorktreeScan scan)
    {
        lock (_gate)
        {
            _scans[scan.Ref] = scan;
        }
    }

    /// <summary>Remembers why a worktree was skipped.</summary>
    /// <param name="worktree">The worktree id.</param>
    /// <param name="reason">Why it can't be read.</param>
    /// <returns>True when it was not skipped for this reason the last time, so the reason is worth a log line.</returns>
    public bool NewSkip(string worktree, string reason)
    {
        lock (_gate)
        {
            var told = _skips.TryGetValue(worktree, out var last) && string.Equals(last, reason, StringComparison.Ordinal);
            _skips[worktree] = reason;
            return !told;
        }
    }

    /// <summary>Forgets why a worktree was skipped, once it was read.</summary>
    /// <param name="worktree">The worktree id.</param>
    public void Readable(string worktree)
    {
        lock (_gate)
        {
            _ = _skips.Remove(worktree);
        }
    }

    /// <summary>Forgets every worktree not in <paramref name="active"/>.</summary>
    /// <param name="active">The ids still tracked and worth scanning.</param>
    public void Retain(IReadOnlySet<string> active)
    {
        lock (_gate)
        {
            foreach (var gone in _scans.Keys.Where(k => !active.Contains(k)).ToList())
            {
                _ = _scans.Remove(gone);
            }

            foreach (var gone in _skips.Keys.Where(k => !active.Contains(k)).ToList())
            {
                _ = _skips.Remove(gone);
            }
        }
    }

    /// <summary>Stores the Terraform roots of a repo.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <param name="roots">The root directories.</param>
    public void SetRoots(string repoRoot, IReadOnlySet<string> roots)
    {
        lock (_gate)
        {
            _roots[repoRoot] = roots;
        }
    }

    /// <summary>The roots the radar last found for a repo.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <returns>The roots; empty when none were read.</returns>
    public IReadOnlySet<string> RootsOf(string repoRoot)
    {
        lock (_gate)
        {
            return _roots.GetValueOrDefault(repoRoot) ?? new HashSet<string>(StringComparer.Ordinal);
        }
    }

    /// <summary>The scans of one repo's worktrees.</summary>
    /// <param name="repoRoot">The repo's main checkout.</param>
    /// <returns>A copy, so a caller reads it without the lock.</returns>
    public IReadOnlyList<WorktreeScan> Of(string repoRoot)
    {
        lock (_gate)
        {
            return [.. _scans.Values.Where(s => string.Equals(s.RepoRoot, repoRoot, StringComparison.Ordinal))];
        }
    }

    /// <summary>The scan of the worktree at a folder.</summary>
    /// <param name="path">The folder.</param>
    /// <returns>The scan, or null.</returns>
    public WorktreeScan? AtPath(string path)
    {
        lock (_gate)
        {
            return _scans.Values.FirstOrDefault(s => string.Equals(s.Path, path, StringComparison.Ordinal));
        }
    }

    /// <summary>The change sets of a list of scans, keyed by worktree id, for <see cref="WorktreeCollisionRules"/>.</summary>
    /// <param name="scans">The scans.</param>
    /// <returns>One set per scan.</returns>
    public static IReadOnlyList<WorktreeChangeSet> SetsOf(IEnumerable<WorktreeScan> scans) => [.. scans.Select(static s => new WorktreeChangeSet(s.Ref, s.Files))];
}
