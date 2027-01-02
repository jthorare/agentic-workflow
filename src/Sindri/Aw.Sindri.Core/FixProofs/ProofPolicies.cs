using Aw.Kernel;
using Aw.Sindri.Core.CardContracts.Settings;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Checks a passing proof against what its card asks for.</summary>
public static class ProofPolicies
{
    /// <summary>Why the proof is not enough for the card.</summary>
    /// <param name="content">The proof, which passed.</param>
    /// <param name="mode">What the card asks for.</param>
    /// <returns>SND-PROOF-012, or null when it is enough.</returns>
    public static Error? Problem(ProofPackContent content, ProofPolicyMode mode)
    {
        ArgumentNullException.ThrowIfNull(content);
        return mode != ProofPolicyMode.MetricDelta || content.Outcomes.Any(IsMeasured)
            ? null
            : SindriErrors.ProofPolicyUnsatisfied.With(
                "The card asks for a measured value that got better, and the proof has none "
                    + "(fix: print a metricDelta outcome, or the owner sets the card to invariant-only)");
    }

    /// <summary>Whether the outcome is a measured value that got better.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <returns>True when it is.</returns>
    internal static bool IsMeasured(ProofOutcome? outcome) =>
        outcome is { Kind: ProofOutcomeKind.Objective, Shape: ProofOutcomeShape.MetricDelta, Improved: true };
}
