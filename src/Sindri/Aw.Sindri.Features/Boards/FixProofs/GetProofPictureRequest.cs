using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>A picture of a card's newest proof (GET /sindri/board-cards/{card}/proof/{side}, issue 7049).</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Side">The commit, "old" or "new".</param>
/// <param name="Key">One screen of the proof by its name, or null for the proof's own picture.</param>
public sealed record GetProofPictureRequest(string Card, string Side, string? Key = null) : IQuery<GetProofPictureResponse>;
