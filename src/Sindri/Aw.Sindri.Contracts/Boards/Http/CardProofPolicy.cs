namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What the owner asks of one card's proof.</summary>
/// <param name="Mode">What the proof has to show.</param>
/// <param name="Reason">Why, in the owner's words, or null.</param>
/// <param name="ExemptHead">The one commit an exemption is for, or null.</param>
/// <param name="SetBy">Who set it.</param>
/// <param name="SetAt">When.</param>
public sealed record CardProofPolicy(ProofPolicyMode Mode, string? Reason = null, string? ExemptHead = null,
    string? SetBy = null, DateTimeOffset? SetAt = null);
