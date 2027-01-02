using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Runs the board's own proof command on a card's pull request.</summary>
/// <param name="Card">The card.</param>
/// <param name="Head">The commit to prove; it must be the pull request's live head.</param>
public sealed record RunBoardProofRequest(string Card, string Head) : IJob<ProveFixResult>;
