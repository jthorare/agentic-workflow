namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A card's check and its newest proof.</summary>
/// <param name="CheckHash">The hash of the check the card has now, or null when it has none.</param>
/// <param name="Check">That check in plain words; empty when it has none.</param>
/// <param name="Proof">The newest proof, or null when there is none.</param>
/// <param name="Age">Whether the proof still speaks for the card; null without a proof.</param>
/// <param name="Tally">How often the card was checked; null when never.</param>
public sealed record GetFixProofResponse(string? CheckHash, IReadOnlyList<string> Check, FixProof? Proof, ProofAge? Age, ProofTally? Tally)
{
    /// <summary>Where the file behind each comparison is; empty without comparisons.</summary>
    public IReadOnlyList<ProofEvidence> Evidence { get; init; } = [];

    /// <summary>The status of the proof for the card's current head and check; null without a proof.</summary>
    public ProofStatus? Status { get; init; }
}
