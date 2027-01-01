using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>A card's check and its newest proof (GET /sindri/board-cards/{card}/proof, issue 7049).</summary>
/// <param name="Card">The card's id.</param>
public sealed record GetFixProofRequest(string Card) : IQuery<GetFixProofResponse>;
