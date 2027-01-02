using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>The owner said what a card's proof has to show.</summary>
/// <param name="Card">The card.</param>
/// <param name="Mode">What it has to show.</param>
/// <param name="PreviousMode">What the card asked for before; null when the board decided.</param>
/// <param name="Reason">Why.</param>
/// <param name="ExemptHead">The one commit an exemption is for.</param>
/// <param name="Actor">Who set it.</param>
public sealed record BoardCardProofPolicySet(BoardCardId Card, ProofPolicyMode Mode, ProofPolicyMode? PreviousMode, string? Reason, string? ExemptHead,
    string Actor);
