using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What 'proof_evaluate' found for a card at one commit.</summary>
/// <param name="Head">The commit that was asked about.</param>
/// <param name="Proven">True when a proof Sindri vouches for passed at that commit.</param>
/// <param name="NeedsSubjective">True when the proof passed and a person must still look.</param>
/// <param name="Reason">Why, in one sentence.</param>
/// <param name="Outcome">The proof's first comparison, or null.</param>
/// <param name="Provenance">Who collected the proof, or null.</param>
public sealed record ProofGateReading(string Head, bool Proven, bool NeedsSubjective, string Reason, ProofOutcome? Outcome = null, string? Provenance = null)
{
    /// <summary>Why the card is not proven.</summary>
    public ProofFailureKind FailureKind { get; init; } = Proven ? ProofFailureKind.None : ProofFailureKind.MissingProof;

    /// <summary>How the proof command ended; -1 when this step ran none to its end.</summary>
    public int ExitCode { get; init; } = -1;

    /// <summary>The end of what the proof command complained about, scrubbed.</summary>
    public string StderrTail { get; init; } = string.Empty;
}
