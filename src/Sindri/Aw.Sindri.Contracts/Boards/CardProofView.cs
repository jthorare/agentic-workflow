namespace Aw.Sindri.Contracts.Boards;

/// <summary>What GET /sindri/board-cards/{card}/proof answers: the card's check and its newest proof.</summary>
/// <param name="CheckHash">The check the card has now, or null.</param>
/// <param name="Proof">The newest proof, or null.</param>
/// <param name="Age">Whether the proof still speaks for the card: current, commit-changed, check-changed or commit-unknown; null without a proof.</param>
public sealed record CardProofView(string? CheckHash = null, FixProofView? Proof = null, string? Age = null)
{
    /// <summary>What the proof establishes for the current check and head.</summary>
    public string? Status { get; init; }

    /// <summary>The card's check now, a line per step.</summary>
    public IReadOnlyList<string> Check { get; init; } = [];

    /// <summary>Where the file behind each comparison is; empty from an older server, whose answer doesn't say.</summary>
    public IReadOnlyList<ProofEvidenceView> Evidence { get; init => field = value ?? []; } = [];

    /// <summary>How often the card was checked, or null when never.</summary>
    public ProofTallyView? Tally { get; init; }
}
