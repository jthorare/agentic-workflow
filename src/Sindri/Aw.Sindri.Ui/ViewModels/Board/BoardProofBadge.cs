using Aw.Sindri.Contracts.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What a Done card says about its proof: one word, its color, and the main before and after.</summary>
/// <param name="Text">The word.</param>
/// <param name="Tone">ok, attention, error or draft: the color family.</param>
/// <param name="Headline">The main outcome in one line, or empty.</param>
internal sealed record BoardProofBadge(string Text, string Tone, string Headline = "")
{
    /// <summary>True for green.</summary>
    public bool IsOk => Is("ok");

    /// <summary>True for amber.</summary>
    public bool IsAttention => Is("attention");

    /// <summary>True for red.</summary>
    public bool IsError => Is("error");

    /// <summary>True for the quiet grey.</summary>
    public bool IsDraft => Is("draft");

    /// <summary>True when there is an outcome to read on the card.</summary>
    public bool HasHeadline => Headline.Length > 0;

    /// <summary>The badge of a card. The first that holds wins: failed, stale, a person must look, proven, exempt, none.</summary>
    /// <param name="read">What the card proved, or null when the board's answer doesn't name it.</param>
    /// <param name="gated">Whether the board asks for proof.</param>
    /// <returns>The badge.</returns>
    internal static BoardProofBadge Of(BoardCardOutcomeView? read, bool gated)
    {
        var (text, tone) =
            read is { Verdict: { } verdict } && !string.Equals(verdict, "fixed", StringComparison.Ordinal) ? (Labels.OutcomeFailed, "error")
            : read?.Status switch
            {
                "stale" => (Labels.OutcomeStale, "attention"),
                "subjectivePending" => (Labels.OutcomeSignOff, "attention"),
                "proven" => (Labels.OutcomeProven, "ok"),
                "exempt" => (Labels.OutcomeExempt, "draft"),
                _ => gated ? (Labels.OutcomeUnproven, "attention") : (Labels.OutcomeLegacy, "draft"),
            };
        return new BoardProofBadge(text, tone, read?.Outcome is { } outcome ? BoardOutcomeItem.Line(outcome) : string.Empty);
    }

    /// <summary>The badge's button for a screen reader.</summary>
    /// <param name="title">The card's title.</param>
    /// <returns>The word, the outcome and what a press does.</returns>
    internal string NameFor(string title) => $"{Text}. {(HasHeadline ? Headline + ". " : string.Empty)}Show the proof of {title}";

    private bool Is(string tone) => string.Equals(Tone, tone, StringComparison.Ordinal);
}
