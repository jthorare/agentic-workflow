using Aw.Sindri.Core.CardContracts.Settings;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>What the owner asks of one card's proof.</summary>
/// <param name="Mode">What the proof has to show.</param>
/// <param name="Reason">Why, in the owner's words; an exemption needs one.</param>
/// <param name="ExemptHead">The one commit an exemption is for.</param>
/// <param name="SetBy">Who set it.</param>
/// <param name="SetAt">When.</param>
public sealed record CardProofPolicy(ProofPolicyMode Mode, string? Reason = null, string? ExemptHead = null, string? SetBy = null, DateTimeOffset? SetAt = null)
{
    /// <summary>The shortest reason for an exemption.</summary>
    public const int MinExemptReason = 10;

    /// <summary>The longest reason.</summary>
    public const int MaxReason = 300;

    /// <summary>Checks the mode, the reason and the commit before they are recorded.</summary>
    /// <returns>Whether the policy can be kept.</returns>
    public bool IsValid() => Enum.IsDefined(Mode)
        && (Mode == ProofPolicyMode.Exempt ? Reason?.Trim().Length >= MinExemptReason && FixProof.IsCommit(ExemptHead) : ExemptHead is null)
        && (Reason is null || (Reason.Length <= MaxReason && IsPlain(Reason)));

    // one line with nothing in it that a screen hides or turns around
    private static bool IsPlain(string text) =>
        !text.AsSpan().ContainsAny('\t', '\n', '\r') && string.Equals(SafeText.Escape(text), text, StringComparison.Ordinal);
}
