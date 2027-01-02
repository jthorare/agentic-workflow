using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>One run of a board's proof command.</summary>
/// <param name="RepoPath">The repo's checkout, whose objects the run borrows.</param>
/// <param name="Pull">The pull request's number.</param>
/// <param name="Head">The commit to prove, as 40 hex characters.</param>
/// <param name="Card">The card.</param>
/// <param name="Run">The run's own name, which is also its folder's.</param>
/// <param name="Config">The command the owner set on the board.</param>
public sealed record ProofCommandAsk(string RepoPath, int Pull, string Head, BoardCardId Card, string Run, ProofRunnerConfig Config)
{
    /// <summary>What the card's proof has to show.</summary>
    public ProofPolicyMode Policy { get; init; } = Config.EffectiveDefaultPolicy();

    /// <summary>The repository, as 'owner/name'; null leaves the accepted pictures out.</summary>
    public string? Repo { get; init; }

    /// <summary>The base branch's name.</summary>
    public string? BaseBranch { get; init; }

    /// <summary>The base branch's newest commit, as far as the forge says it.</summary>
    public string? BaseSha { get; init; }

    /// <summary>Whether the command runs on the base and on the head in turn.</summary>
    public bool IsPaired => Config.Mode == ProofRunnerMode.PairedBenchmark && Policy != ProofPolicyMode.InvariantOnly;
}
