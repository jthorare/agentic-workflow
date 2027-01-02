using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.Boards;

/// <summary><see cref="ITerraformClaims"/> from the radar's cache (#5511 PR 4): the roots a launch's worktree changes, and which other worktree of the repo changed files inside them. No git call.</summary>
/// <param name="cache">What the radar last read.</param>
[AwService(AwServiceLifetime.Singleton, typeof(ITerraformClaims))]
internal sealed class TerraformClaims(WorktreeChangeCache cache) : ITerraformClaims
{
    public ValueTask<TerraformClaim?> Conflict(string worktreePath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktreePath);
        if (cache.AtPath(worktreePath) is not { } mine)
        {
            return ValueTask.FromResult<TerraformClaim?>(null);   // why: a tree the radar never read (new, or the radar is off) claims nothing, so the launch goes on
        }

        var roots = cache.RootsOf(mine.RepoRoot);
        var others = cache.Of(mine.RepoRoot).Where(s => !string.Equals(s.Ref, mine.Ref, StringComparison.Ordinal)).ToList();
        foreach (var root in roots.Where(r => WorktreeCollisionRules.Claimants(WorktreeChangeCache.SetsOf([mine]), roots, r).Count > 0).Order(StringComparer.Ordinal))
        {
            var holders = WorktreeCollisionRules.Claimants(WorktreeChangeCache.SetsOf(others), roots, root);
            if (holders.Count > 0)
            {
                return ValueTask.FromResult<TerraformClaim?>(new TerraformClaim(root, [.. others.Where(o => holders.Contains(o.Ref, StringComparer.Ordinal)).Select(static o => o.Branch).Order(StringComparer.Ordinal)]));
            }
        }

        return ValueTask.FromResult<TerraformClaim?>(null);
    }
}
