namespace Aw.Sindri.Contracts.Boards;

/// <summary>What one card proved.</summary>
/// <param name="Card">The card.</param>
/// <param name="CardTitle">Its title, as served.</param>
/// <param name="Column">Its column.</param>
/// <param name="Finished">True when cleanup archived the card as finished.</param>
/// <param name="Status">proven, subjectivePending, stale, exempt or unproven.</param>
/// <param name="PrimaryPr">Its pull request, or null.</param>
/// <param name="Outcome">The proof's first comparison, or null.</param>
/// <param name="OutcomeCount">How many comparisons the proof holds.</param>
/// <param name="Verdict">What the proof found, or null without one.</param>
public sealed record BoardCardOutcomeView(
    string Card, string CardTitle, string Column, bool Finished, string Status, string? PrimaryPr = null,
    ProofOutcomeView? Outcome = null, int OutcomeCount = 0, string? Verdict = null);
