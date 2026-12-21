namespace Aw.Sindri.Core.Worktrees;

/// <summary>Port: which other active worktree already claims a Terraform root that a launch's worktree changes (#5511 PR 4, SND-WT-011). It answers from what the collision radar last saw and starts no git call.</summary>
public interface ITerraformClaims
{
    /// <summary>The first Terraform root the worktree at <paramref name="worktreePath"/> changes that another active worktree of the same repo changes too.</summary>
    /// <param name="worktreePath">The folder the launch will run in.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>The claim, or null when there is none or the radar has no data for that folder (the launch then goes on).</returns>
    public ValueTask<TerraformClaim?> Conflict(string worktreePath, CancellationToken cancellationToken);
}
