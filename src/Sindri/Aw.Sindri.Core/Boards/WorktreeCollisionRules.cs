using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.Boards;

/// <summary>The pure file and Terraform-root collision check across active worktrees (#5511 PR 4). No git, no model.</summary>
public static class WorktreeCollisionRules
{
    private static readonly string[] _markers = ["backend.tf", ".terraform.lock.hcl"];

    /// <summary>True when the path is a file that marks its directory as a Terraform root.</summary>
    /// <param name="path">A repo-relative path.</param>
    /// <returns>True for backend.tf and .terraform.lock.hcl.</returns>
    public static bool IsRootMarker(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        path = path.Replace('\\', '/');   // why: a Windows checkout reports back-slashes; the rules compare with '/'
        return _markers.Any(m => string.Equals(m, path, StringComparison.Ordinal) || path.EndsWith("/" + m, StringComparison.Ordinal));
    }

    /// <summary>The Terraform root directories a set of paths names, by their marker files. A shared 'modules/' directory has no marker, so it is never a root.</summary>
    /// <param name="paths">Repo-relative paths, for example the repo's tracked files.</param>
    /// <returns>The directories ('' for the repo root).</returns>
    public static IReadOnlySet<string> RootsOf(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return paths.Where(IsRootMarker).Select(static p => p.Replace('\\', '/').LastIndexOf('/') is var cut and >= 0 ? p.Replace('\\', '/')[..cut] : string.Empty).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Finds every pair of worktrees that overlap.</summary>
    /// <param name="diffs">The active worktrees' changes.</param>
    /// <param name="roots">The Terraform root directories (<see cref="RootsOf"/>).</param>
    /// <returns>One collision per pair and kind: a Blocking one per shared root, a Warning one for the shared files outside every shared root.</returns>
    public static IReadOnlyList<WorktreeCollision> Detect(IReadOnlyList<WorktreeChangeSet> diffs, IReadOnlySet<string> roots)
    {
        ArgumentNullException.ThrowIfNull(diffs);
        ArgumentNullException.ThrowIfNull(roots);
        var found = new List<WorktreeCollision>();
        var ordered = diffs.OrderBy(static d => d.Worktree, StringComparer.Ordinal).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            for (var j = i + 1; j < ordered.Count; j++)
            {
                if (!string.Equals(ordered[i].Worktree, ordered[j].Worktree, StringComparison.Ordinal))   // why: one key never pairs with itself, so a duplicate entry can't collide with its twin
                {
                    found.AddRange(Pair(ordered[i], ordered[j], roots));
                }
            }
        }

        return found;
    }

    /// <summary>The Terraform roots an active worktree has already claimed, for the pre-dispatch check.</summary>
    /// <param name="diffs">The active worktrees' changes.</param>
    /// <param name="roots">The Terraform root directories.</param>
    /// <param name="root">The root a new launch targets.</param>
    /// <returns>The names of the worktrees that changed a file inside <paramref name="root"/>.</returns>
    public static IReadOnlyList<string> Claimants(IReadOnlyList<WorktreeChangeSet> diffs, IReadOnlySet<string> roots, string root)
    {
        ArgumentNullException.ThrowIfNull(diffs);
        ArgumentNullException.ThrowIfNull(roots);
        ArgumentNullException.ThrowIfNull(root);
        return [.. diffs.Where(d => FilesOf(d).Any(f => RootFor(f, roots) is { } r && string.Equals(r, root, StringComparison.Ordinal))).Select(static d => d.Worktree)];
    }

    private static IEnumerable<WorktreeCollision> Pair(WorktreeChangeSet a, WorktreeChangeSet b, IReadOnlySet<string> roots)
    {
        var (aFiles, bFiles) = (FilesOf(a), FilesOf(b));
        var shared = new HashSet<string>(aFiles.Intersect(bFiles, StringComparer.Ordinal), StringComparer.Ordinal);
        var sharedRoots = aFiles.Select(f => RootFor(f, roots)).OfType<string>()
            .Intersect(bFiles.Select(f => RootFor(f, roots)).OfType<string>(), StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToList();
        foreach (var root in sharedRoots)
        {
            var inside = aFiles.Concat(bFiles).Where(f => string.Equals(RootFor(f, roots), root, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            yield return new WorktreeCollision(a.Worktree, b.Worktree, inside, root, CollisionSeverity.Blocking);
        }

        var plain = shared.Where(f => !(RootFor(f, roots) is { } r && sharedRoots.Exists(x => string.Equals(x, r, StringComparison.Ordinal)))).Order(StringComparer.Ordinal).ToList();
        if (plain.Count > 0)
        {
            yield return new WorktreeCollision(a.Worktree, b.Worktree, plain, TerraformRoot: null, CollisionSeverity.Warning);
        }
    }

    // why: a set deserialized or built by hand may hold a null list; it counts as no files
    private static IReadOnlyList<string> FilesOf(WorktreeChangeSet set) => set.Files ?? [];

    // why: a marker at the repo root makes the whole repo one root (''), so any two trees that change a file there block each other; a nested root wins by its longer path
    private static string? RootFor(string file, IReadOnlySet<string> roots)
    {
        file = file.Replace('\\', '/');
        string? best = null;
        foreach (var root in roots)
        {
            var inside = root.Length == 0 || file.StartsWith(root + "/", StringComparison.Ordinal);
            if (inside && (best is null || root.Length > best.Length))
            {
                best = root;
            }
        }

        return best;
    }
}
