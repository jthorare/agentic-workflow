using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>When the owner's exemption of a card counts.</summary>
public static class BoardCardExemptions
{
    /// <summary>Whether the owner asks for no proof of this commit.</summary>
    /// <param name="policy">The card's policy.</param>
    /// <param name="head">The commit; null when nothing says it.</param>
    /// <returns>True only for the one commit the owner named; an unknown commit is taken to be that one.</returns>
    public static bool Holds(CardProofPolicy? policy, string? head) =>
        policy is { Mode: ProofPolicyMode.Exempt } && OwnerApproval.IsOwner(policy.SetBy)
        && (head is null || string.Equals(policy.ExemptHead, head, StringComparison.OrdinalIgnoreCase));
}
