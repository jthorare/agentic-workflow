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
public sealed record ProofCommandAsk(string RepoPath, int Pull, string Head, BoardCardId Card, string Run, ProofRunnerConfig Config);
