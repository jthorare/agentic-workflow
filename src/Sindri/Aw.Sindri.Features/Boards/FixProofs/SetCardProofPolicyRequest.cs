using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Says what a card's proof has to show (POST /sindri/board-cards/proof-policy). The owner's only, at this computer.</summary>
/// <param name="Card">The card.</param>
/// <param name="Mode">What the proof has to show.</param>
/// <param name="Head">For an exemption, the pull request's newest commit as the owner saw it; null takes the newest one.</param>
/// <param name="Reason">Why; an exemption needs one.</param>
public sealed record SetCardProofPolicyRequest(string Card, ProofPolicyMode Mode, string? Head = null, string? Reason = null)
    : ICommand<SetCardProofPolicyResponse>;
