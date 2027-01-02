using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>What a card's proof has to show after the change.</summary>
/// <param name="Card">The card.</param>
/// <param name="Policy">The policy now.</param>
public sealed record SetCardProofPolicyResponse(BoardCardId Card, CardProofPolicy Policy);
