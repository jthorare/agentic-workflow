using System.Globalization;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api.Workflows;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>
/// What a card shows beside its title and labels: the four steps of its life, its status, the run's steps, why it stands still, its pull request and its
/// subtasks. The desktop's card works each of them out, so that both apps say the same. Two that say the same are equal, and a card then keeps its drawing.
/// </summary>
internal sealed record CardLook
{
    /// <summary>A card that Sindri says nothing more about.</summary>
    internal static readonly CardLook None = new();

    private static readonly BoardCardPorts _noActions = new(static (_, _) => Task.FromResult<Kernel.Error?>(null), static (_, _) => Task.FromResult(false));

    /// <summary>Gets Todo, Agent, PR and Merged, each with its state.</summary>
    public IReadOnlyList<BoardLifecycleStage> Rail { get; private init; } = [];

    /// <summary>Gets the status line as Sindri made it, or null.</summary>
    public string? Status { get; private init; }

    /// <summary>Gets a value indicating whether a person must act.</summary>
    public bool NeedsYou { get; private init; }

    /// <summary>Gets a value indicating whether its agent works now.</summary>
    public bool IsRunning { get; private init; }

    /// <summary>Gets the steps of its latest run.</summary>
    public IReadOnlyList<BoardRunStepViewModel> Steps { get; private init; } = [];

    /// <summary>Gets why the run stopped and what to do, or how Sindri gets it going again, or null.</summary>
    public string? Stop { get; private init; }

    /// <summary>Gets why Auto-move left it where it is, or null.</summary>
    public string? AutoMove { get; private init; }

    /// <summary>Gets its priority, due date, labels and whether it is out of automation.</summary>
    public IReadOnlyList<PhoneChip> Badges { get; private init; } = [];

    /// <summary>Gets its pull request, or null.</summary>
    public CardPull? Pull { get; private init; }

    /// <summary>Gets the line about its parent and its subtasks, or null.</summary>
    public string? Family { get; private init; }

    /// <summary>Gets its subtasks.</summary>
    public IReadOnlyList<BoardSubtaskRow> Subtasks { get; private init; } = [];

    /// <summary>Gets how many worktrees it has and that its agent ended, or null.</summary>
    public string? Work { get; private init; }

    /// <summary>Gets a value indicating whether the page has a part about the run.</summary>
    public bool HasRun => Steps.Count > 0 || Stop is not null;

    /// <summary>Gets a value indicating whether the page has a part about its family.</summary>
    public bool HasFamily => Family is not null || Subtasks.Count > 0;

    /// <summary>The mark of a running step in a row of a list: at that size the font's dotted ring is a hairline nobody sees.</summary>
    internal const string Running = "◐";

    /// <summary>Gets the rail as one line, for a row of a list.</summary>
    public string RailText => string.Join("  ", Rail.Select(static s => $"{(s.IsActive ? Running : s.Glyph)}\u00A0{s.Label}"));   // why: a line never ends between a mark and its word

    /// <summary>Gets what VoiceOver reads for the rail.</summary>
    public string RailSpoken => string.Join(", ", Rail.Select(static s => s.Name));

    internal static CardLook Of(BoardCardView card, TimeProvider clock)
    {
        var seen = new BoardCardViewModel(card, _noActions with { Clock = clock });
        var family = BoardFamily.Of(card, clock.GetUtcNow());
        return Seen(seen, card.Status) with
        {
            Steps = StepsOf(card.LatestRun, clock),
            Stop = StopOf(seen, card.LatestRun),
            AutoMove = Said(card.Card.AutoMove?.Text),
            Badges = BadgesOf(card.Card),
            Pull = PullOf(card.Pr, card.Card.PrimaryPr, seen.PrStateNote, seen.IsPrMerged),
            Family = Said(family.Line),
            Subtasks = family.Rows,
            Work = WorkOf(card, seen.AgentEnded),
        };
    }

    internal static CardLook Of(BoardPrOnlyCardView card, TimeProvider clock) =>
        Seen(new BoardCardViewModel(card, _noActions with { Clock = clock }), card.Status)
            with
        { Pull = PullOf(card.Pr, reference: null, string.Empty, merged: false), };

    internal static CardLook Of(BoardSessionOnlyCardView card, TimeProvider clock) =>
        Seen(new BoardCardViewModel(card, _noActions with { Clock = clock }), served: null);

    // why: the lists compare by what they hold, or every read of the board would draw every card again
    public bool Equals(CardLook? other) =>
        other is not null
        && (Status, NeedsYou, IsRunning, Stop, AutoMove, Pull, Family, Work)
            == (other.Status, other.NeedsYou, other.IsRunning, other.Stop, other.AutoMove, other.Pull, other.Family, other.Work)
        && Rail.SequenceEqual(other.Rail) && Steps.SequenceEqual(other.Steps) && Badges.SequenceEqual(other.Badges) && Subtasks.SequenceEqual(other.Subtasks);

    public override int GetHashCode() => HashCode.Combine(Status, NeedsYou, IsRunning, Stop, AutoMove, Pull, Family, Work);

    private static CardLook Seen(BoardCardViewModel card, CardStatusView? served) => new()
    {
        Rail = card.Stages,
        Status = Said(card.CardLine),
        NeedsYou = served?.NeedsYou ?? (card.IsWaiting && !card.IsDoneColumn),
        IsRunning = card.IsToneActive,
    };

    private static List<BoardRunStepViewModel> StepsOf(BoardCardRunSummaryView? run, TimeProvider clock) =>
        BoardRunFormatting.BuildSteps(run, clock.GetUtcNow(), stale: false);

    private static string? StopOf(BoardCardViewModel card, BoardCardRunSummaryView? run)
    {
        if (run?.Recovery is { } recovery)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{BoardText.Clean(recovery.Reason)} Try {recovery.Try} of {recovery.Tries}.");
        }

        if (card.HasStopReason)
        {
            return string.Join(' ', new[] { card.StopReasonText, card.StopNextStep }.Where(static t => t.Length > 0));
        }

        return run?.Outcome is { } outcome && outcome.Undone(run.Status) ? Said(outcome.Text) : null;
    }

    private static List<PhoneChip> BadgesOf(BoardCardRowView card) =>
    [
        .. card.HandsOff ? (PhoneChip[])[new("hands off", PhoneTone.Warning)] : [],
        .. Said(card.Priority) is { } priority ? (PhoneChip[])[new($"priority {priority}", PhoneTone.Neutral)] : [],
        .. Said(card.Due) is { } due ? (PhoneChip[])[new($"due {due}", PhoneTone.Neutral)] : [],
        .. BoardText.Clean(card.Labels).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(static l => new PhoneChip(l, PhoneTone.Neutral)),
    ];

    private static CardPull? PullOf(BoardPrStatusView? open, string? reference, string state, bool merged)
    {
        if (CardPull.Read(open?.Pr ?? reference) is not { } at)
        {
            return null;
        }

        var name = open?.Pr ?? reference ?? string.Empty;
        return open is null
            ? new CardPull(name, Title: null, merged ? "Merged" : state.Length > 0 ? state : "Not open", at.Repo, at.Number)
            : new CardPull(name, Said(open.Title), OpenLine(open), at.Repo, at.Number) { IsOpen = true, IsReady = IsReady(open) };
    }

    private static bool IsReady(BoardPrStatusView open) => !open.Draft && string.Equals(open.Radar, "ready_merge", StringComparison.Ordinal);

    private static string OpenLine(BoardPrStatusView open) => string.Join(" · ", new[]
    {
        open.Pr,
        Said(open.Author) is { } author ? "by " + author : string.Empty,
        open is { Additions: { } more, Deletions: { } less } ? string.Create(CultureInfo.InvariantCulture, $"+{more} −{less}") : string.Empty,
        open.Draft ? "draft" : string.Empty,
        BoardBucket.Of(open.Radar)?.Label ?? string.Empty,
    }.Where(static t => t.Length > 0));

    private static string? WorkOf(BoardCardView card, bool ended) => Said(string.Join(' ', new[]
    {
        card.Worktrees is { Count: > 0 } trees
            ? string.Create(CultureInfo.InvariantCulture, $"{trees.Count} {(trees.Count == 1 ? "worktree" : "worktrees")}.")
            : string.Empty,
        !ended ? string.Empty
            : card.ResumeRefusal is { } refused ? $"Its agent ended. {BoardText.Refusal(refused)}"
            : "Its agent ended and can be resumed with a message.",
    }.Where(static t => t.Length > 0)));

    private static string? Said(string? text) => BoardText.Clean(text) is { Length: > 0 } clean ? clean : null;
}
