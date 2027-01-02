using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>One comparison in the card's details: the metric and its kind, then the values, the difference and Open.</summary>
/// <param name="Headline">What changed.</param>
/// <param name="Metric">What was measured.</param>
/// <param name="Values">The old and the new value.</param>
/// <param name="Delta">The difference, or empty.</param>
/// <param name="KindText">Objective or Subjective.</param>
/// <param name="IsImproved">False when the new value is worse.</param>
/// <param name="Evidence">Where the file behind it is, or null when the server doesn't say.</param>
internal sealed record BoardProofOutcome(
    string Headline, string Metric, string Values, string Delta, string KindText, bool IsImproved, ProofEvidenceView? Evidence)
{
    /// <summary>True when there is a difference to show.</summary>
    public bool HasDelta => Delta.Length > 0;

    /// <summary>True when the file can be opened.</summary>
    public bool CanOpen => Evidence?.Path is not null;

    /// <summary>True when Sindri no longer holds the file; the numbers stay.</summary>
    public bool IsPruned => Evidence is { Path: null };

    /// <summary>The row for a screen reader and the tooltip.</summary>
    public string Name => $"{Headline}. {KindText}. {Metric}: {Values}"
        + $"{(HasDelta ? $" ({Delta})" : string.Empty)}{(IsPruned ? $". {Labels.OutcomePruned}" : string.Empty)}";

    /// <summary>The Open button's name.</summary>
    public string OpenName => $"{Labels.OutcomeOpen} the evidence of {Metric}";

    /// <summary>The comparisons of a proof.</summary>
    /// <param name="proof">The proof.</param>
    /// <param name="evidence">Where the files are.</param>
    /// <returns>One row each, in the proof's order.</returns>
    internal static IReadOnlyList<BoardProofOutcome> Of(FixProofView proof, IReadOnlyList<ProofEvidenceView> evidence) =>
    [
        .. proof.Outcomes.Select(o => new BoardProofOutcome(
            BoardText.Clean(o.Headline), BoardText.Clean(o.Metric), BoardOutcomeItem.Values(o), BoardText.Clean(o.Delta),
            string.Equals(o.Kind, "subjective", StringComparison.Ordinal) ? Labels.OutcomeSubjective : Labels.OutcomeObjective,
            o.Improved, evidence.FirstOrDefault(e => string.Equals(e.Ref, o.EvidenceRef, StringComparison.Ordinal)))),
    ];
}
