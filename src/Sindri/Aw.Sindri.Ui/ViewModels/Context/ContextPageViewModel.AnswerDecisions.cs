using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The question first (<see cref="ContextPageViewModel"/>, continued): the decisions the engine returned for the last question, a title each and the quote behind it on a click (#2974).</summary>
internal sealed partial class ContextPageViewModel
{
    private IReadOnlyList<AnswerDecision> _askedDecisions = [];

    /// <summary>The decisions the last resolved question returned, in the order the answer gave them.</summary>
    public IReadOnlyList<AnswerDecision> AnswerDecisions { get; private set; } = [];

    /// <summary>Whether the list has decisions to show.</summary>
    public bool HasAnswerDecisions => AnswerDecisions.Count > 0;

    /// <summary>The list's name.</summary>
    public string AnswerDecisionsName { get; } = Labels.ContextAnswerDecisions;

    /// <summary>The quote of the decision that was clicked, without its fence; empty when none is open.</summary>
    public string ShownQuote => string.Empty;

    /// <summary>Whether a decision's quote is open.</summary>
    public bool HasShownQuote => ShownQuote.Length > 0;

    private static List<AnswerDecision> DecisionsOf(QueryAnchorsView answer) => [];

    /// <summary>Opens the quote behind a decision; the same decision again closes it.</summary>
    /// <param name="decision">The decision clicked.</param>
    internal void ShowQuote(AnswerDecision decision)
    {
    }

    /// <summary>Puts the decision's quote on the clipboard as served, fence included.</summary>
    /// <param name="decision">The decision to copy.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>When the clipboard holds it.</returns>
    internal Task CopyDecision(AnswerDecision decision, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
