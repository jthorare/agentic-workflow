using System.Net;
using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Context;

namespace Aw.Sindri.Ui.ViewModels.Context;

/// <summary>The question first (<see cref="ContextPageViewModel"/>, continued): the decisions the engine returned for the last question, a title each and the quote behind it on a click (#2974).</summary>
internal sealed partial class ContextPageViewModel
{
    private const string DecisionKind = "decision";
    private const string DecisionsSection = "decisions";

    private static readonly Regex _fence = new("^<untrusted[^>]*>(?<body>.*)</untrusted>$", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    private AnswerDecision? _openDecision;

    private IReadOnlyList<AnswerDecision> _askedDecisions = [];

    /// <summary>The decisions the last resolved question returned, in the order the answer gave them.</summary>
    public IReadOnlyList<AnswerDecision> AnswerDecisions { get; private set; } = [];

    /// <summary>Whether the list has decisions to show.</summary>
    public bool HasAnswerDecisions => AnswerDecisions.Count > 0;

    /// <summary>The list's name.</summary>
    public string AnswerDecisionsName { get; } = Labels.ContextAnswerDecisions;

    /// <summary>The quote of the decision that was clicked, without its fence; empty when none is open.</summary>
    public string ShownQuote => _openDecision?.Quote ?? string.Empty;

    /// <summary>Whether a decision's quote is open.</summary>
    public bool HasShownQuote => ShownQuote.Length > 0;

    // The items of the answer's decisions section, in the answer's order: the wording is the title, the text is the fenced quote.
    private static List<AnswerDecision> DecisionsOf(QueryAnchorsView answer) =>
        [.. (answer.Sections ?? [])
            .Where(s => string.Equals(s.Name, DecisionsSection, StringComparison.Ordinal))
            .SelectMany(s => s.Items ?? [])
            .Where(i => string.Equals(i.Kind, DecisionKind, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(i.Title))
            .Select(i => new AnswerDecision(i.Title!.Trim(), Unfenced(i.Text ?? string.Empty), i.Text ?? string.Empty))];   // why: the Where above drops items whose Title is null or blank

    // The quote for the eye: the fence's tags go, and its escapes (&lt; and the like) read as the characters they stand for.
    private static string Unfenced(string fenced) =>
        WebUtility.HtmlDecode(_fence.Match(fenced.Trim()) is { Success: true } m ? m.Groups["body"].Value : fenced).Trim();

    // Called with ShowAnswerFiles: a question that resolved keeps its decisions on the page.
    private void ShowAnswerDecisions(bool fromQuestion)
    {
        AnswerDecisions = fromQuestion ? _askedDecisions : [];
        _openDecision = null;
    }

    private void ForgetAnswerDecisions()
    {
        AnswerDecisions = [];
        _openDecision = null;
    }

    private void ChangedAnswerDecisions()
    {
        OnChanged(nameof(AnswerDecisions));
        OnChanged(nameof(HasAnswerDecisions));
        OnChanged(nameof(ShownQuote));
        OnChanged(nameof(HasShownQuote));
    }

    /// <summary>Opens the quote behind a decision; the same decision again closes it.</summary>
    /// <param name="decision">The decision clicked.</param>
    internal void ShowQuote(AnswerDecision decision)
    {
        _openDecision = _openDecision == decision ? null : decision;
        OnChanged(nameof(ShownQuote));
        OnChanged(nameof(HasShownQuote));
    }

    /// <summary>Puts the decision's quote on the clipboard as served, fence included.</summary>
    /// <param name="decision">The decision to copy.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>When the clipboard holds it.</returns>
    internal async Task CopyDecision(AnswerDecision decision, CancellationToken cancellationToken = default) =>
        _ = await Ports.Clipboard.SetText(decision.Fenced, cancellationToken).ConfigureAwait(true);
}
