using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>A picture of a card's newest proof (GET /sindri/board-cards/{card}/proof/{side}, issue 7049).</summary>
/// <param name="Card">The card's id.</param>
/// <param name="Side">The commit.</param>
public sealed record GetProofPictureRequest(string Card, ProofSide Side) : IQuery<GetProofPictureResponse>;
