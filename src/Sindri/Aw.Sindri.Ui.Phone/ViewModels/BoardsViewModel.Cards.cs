using System.Globalization;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <content>What the board says about each card.</content>
internal sealed partial class BoardsViewModel
{
    private List<CardFacts> In(string column) =>
    [
        .. (_board?.Cards ?? []).Where(c => string.Equals(c.Card.Column, column, StringComparison.Ordinal)).Select(Stored),
        .. (_board?.PrOnly ?? []).Where(c => string.Equals(c.Column, column, StringComparison.Ordinal))
            .Select(static c => new CardFacts("pr:" + c.Pr.Pr, BoardText.Clean(c.Pr.Title), PrChips(c.Pr)) { PullRequest = CardRefs.PullRequest(c.Pr.Url, c.Pr.Pr), Sessions = c.Sessions ?? [] }),
        .. (_board?.SessionOnly ?? []).Where(c => string.Equals(c.Column, column, StringComparison.Ordinal))
            .Select(static c => new CardFacts("session:" + c.IssueKey + "\n" + c.Title, BoardText.Clean(c.Title), [.. Plain(Some(c.IssueKey)), .. Agent(c.State)]) { Issue = c.IssueKey, Sessions = c.Sessions ?? [] }),
    ];

    // why: two sessions with the same words are still two cards
    private static List<CardFacts> Named(List<CardFacts> cards) =>
        [.. cards.GroupBy(static c => c.Id, StringComparer.Ordinal).SelectMany(static same => same.Select(static (c, at) => at == 0 ? c : c with { Id = string.Create(CultureInfo.InvariantCulture, $"{c.Id}\n{at}") }))];

    private CardFacts Stored(BoardCardView card) => WithRun(
        new CardFacts(card.Card.Id, BoardText.Clean(card.Card.Title), StoredChips(card))
        {
            Stored = card.Card,
            MoveTo = MoveTo(card.Card.Column),
            Issue = card.Card.IssueKey,
            PullRequest = CardRefs.PullRequest(card.Pr?.Url, card.Pr?.Pr ?? card.Card.PrimaryPr),
            Decisions = card.Decisions ?? [],
            Sessions = card.Sessions ?? [],
        },
        card.LatestRun);

    private static CardFacts WithRun(CardFacts card, BoardCardRunSummaryView? run) => run is null
        ? card
        : card with
        {
            Line = RunLine(run),
            Question = BoardText.Clean(run.WaitingQuestion) is { Length: > 0 } asked ? asked : null,
            Run = run.RunId,
            LiveSession = run.LaunchSession,
        };

    private static List<PhoneChip> StoredChips(BoardCardView card) =>
    [
        .. Plain(Some(card.Card.IssueKey)),
        .. Agent(card.LatestRun?.Status),
        .. !Waits(card) ? [] : (PhoneChip[])[new("needs you", PhoneTone.Warning)],
        .. card.Pr is { } pr ? PrChips(pr) : Plain(Some(card.Card.PrimaryPr)),
    ];

    private List<string> MoveTo(string column) => [.. (_board?.Board.Columns ?? []).Where(c => !string.Equals(c, column, StringComparison.Ordinal))];

    // why: an agent can stop without a question, and then it waits for a line in its terminal
    private static bool Waits(BoardCardView card) =>
        card.Decisions is { Count: > 0 } || (card.LatestRun is { } run && (run.WaitingQuestion is not null || string.Equals(run.Status, "waiting", StringComparison.Ordinal)));

    // Which step the run is at, or why it stopped.
    private static string? RunLine(BoardCardRunSummaryView? run) => run switch
    {
        { Status: "failed", Error: { Length: > 0 } why } => BoardText.Clean(why),
        { Status: "running" or "waiting", CurrentStepTitle: { Length: > 0 } step, CompletedSteps: { } done, TotalSteps: { } all } =>
            string.Create(CultureInfo.InvariantCulture, $"Step {Math.Min(done + 1, all)} of {all}: {BoardText.Clean(step)}"),
        { Status: "running" or "waiting", CurrentStepTitle: { Length: > 0 } step } => BoardText.Clean(step),
        _ => null,
    };

    private static List<PhoneChip> PrChips(BoardPrStatusView pr) =>
    [
        .. Plain(Some(pr.Pr, pr.Draft ? "draft" : null)),
        .. string.IsNullOrEmpty(pr.Ci) || string.Equals(pr.Ci, "none", StringComparison.Ordinal) ? [] : (PhoneChip[])[new("checks " + pr.Ci, CiTone(pr.Ci))],
        .. Labels.BoardReview(pr.Review) is { Length: > 0 } review ? (PhoneChip[])[new(review, ReviewTone(pr.Review))] : [],
        .. pr.Conflict is true ? (PhoneChip[])[new("conflict", PhoneTone.Error)] : [],
    ];

    private static PhoneTone CiTone(string ci) => ci switch
    {
        "pass" => PhoneTone.Ok,
        "fail" => PhoneTone.Error,
        "running" => PhoneTone.Primary,
        _ => PhoneTone.Neutral,
    };

    private static PhoneTone ReviewTone(string? review) => review switch
    {
        "approved" => PhoneTone.Ok,
        "waiting" or "changes_requested" => PhoneTone.Warning,
        _ => PhoneTone.Neutral,
    };

    // A run's or a session's state. A waiting one says "needs you" by itself.
    private static IEnumerable<PhoneChip> Agent(string? status) => status switch
    {
        null or "" or "waiting" => [],
        "running" => [new("agent running", PhoneTone.Ok)],
        "queued" => [new("agent queued", PhoneTone.Primary)],
        "failed" => [new("run failed", PhoneTone.Error)],
        _ => [new(status, PhoneTone.Neutral)],
    };

    private static List<PhoneChip> Plain(List<string> texts) => [.. texts.Select(static t => new PhoneChip(t, PhoneTone.Neutral))];

    private static List<string> Some(params string?[] values) => [.. values.OfType<string>().Where(static v => v.Length > 0)];
}
