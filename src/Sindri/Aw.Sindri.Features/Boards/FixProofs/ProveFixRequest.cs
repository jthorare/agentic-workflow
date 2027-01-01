using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Run a card's check three times on the old commit and three times on the new one (POST /sindri/board-cards/prove, a job; issue 7049). It takes no verdict.</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Old">The commit before the repair; null takes the one the card's branch left the usual branch at.</param>
public sealed record ProveFixRequest(string Card, string? Old = null) : IJob<ProveFixResult>;
