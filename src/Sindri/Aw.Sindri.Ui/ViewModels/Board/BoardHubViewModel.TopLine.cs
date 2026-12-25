namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// The board's top line: who waits first (<see cref="BoardHubViewModel"/>, continued; issue 6076). The named card, "n more" and the facts are ported from Clawban,
/// rust/crates/clawban-kit/src/board/next_bar.rs and rust/apps/mac/src/screens/board/next.rs at aba9edb. See NOTICE.md.
/// </summary>
internal sealed partial class BoardHubViewModel
{
    private BoardCardViewModel[] _waiting = [];

    /// <summary>The waiting card the top line names, or null when no card waits.</summary>
    public BoardCardViewModel? FirstWaiting => _waiting.Length > 0 ? _waiting[0] : null;

    /// <summary>True when a card waits.</summary>
    public bool HasWaiting => _waiting.Length > 0;

    /// <summary>True when no card waits.</summary>
    public bool NobodyWaits => !HasWaiting;

    /// <summary>The named card's title when something is asked of the person, or empty.</summary>
    public string UrgentTitle => FirstWaiting is { IsFailed: false } card ? card.Title : string.Empty;

    /// <summary>The named card's title when it failed, or empty.</summary>
    public string UrgentFailedTitle => FirstWaiting is { IsFailed: true } card ? card.Title : string.Empty;

    /// <summary>What follows the title.</summary>
    public string UrgentReason => FirstWaiting?.TopLineReason ?? string.Empty;

    /// <summary>The whole sentence.</summary>
    public string UrgentName => UrgentTitle + UrgentFailedTitle + UrgentReason;

    /// <summary>True when the named card failed.</summary>
    public bool IsUrgentFailed => FirstWaiting?.IsFailed == true;

    /// <summary>"Answer" for a question, else "Open".</summary>
    public string UrgentButtonText => FirstWaiting?.AsksSomething == true ? Labels.BoardTopAnswer : Labels.BoardTopOpen;

    /// <summary>True when more cards than the named one wait.</summary>
    public bool HasMore => _waiting.Length > 1;

    /// <summary>"2 more", or empty.</summary>
    public string MoreText => HasMore ? Labels.BoardTopMore(_waiting.Length - 1) : string.Empty;

    /// <summary>"+2", or empty: what a line without room says for "2 more".</summary>
    public string MoreShortText => HasMore ? Labels.BoardTopMoreShort(_waiting.Length - 1) : string.Empty;

    /// <summary>"2 running · 9 open".</summary>
    public string FactsText => Labels.BoardTopFacts(RunningCount, OpenCount);

    /// <summary>What stands behind the two counts: the pull requests, the repo, the Linear project and Auto-move.</summary>
    public string FactsDetail => string.Join(
        " · ",
        new[] { HasOpenPrs ? PrSummaryText : string.Empty, RepoPillText, ProjectPillText, BoardAutoMove ? AutoMoveText : string.Empty }.Where(static part => part.Length > 0));

    /// <summary>True when the call to connect GitHub stands on the line: it isn't connected and nobody waits.</summary>
    public bool ShowsConnectOnLine => ShowsConnect && NobodyWaits;

    /// <summary>Opens a waiting card's panel.</summary>
    /// <param name="card">The card the line named when the press began.</param>
    internal void OpenWaiting(BoardCardViewModel? card)
    {
        if (card is not null && Columns.Any(column => column.All.Contains(card)))
        {
            SelectCard(card);
        }
    }

    /// <summary>Opens the waiting card after the open one; after the named one when no waiting card is open.</summary>
    internal void ShowNextWaiting()
    {
        if (_waiting.Length == 0)
        {
            return;
        }

        var open = SelectedCard is { } selected ? Array.IndexOf(_waiting, selected) : -1;
        SelectCard(_waiting[(Math.Max(open, 0) + 1) % _waiting.Length]);
    }

    // The order of the Needs-you list (NeedsYouOrder): questions newest first, then what waits longest, then failures newest first, then what is only left behind
    private void RefreshTopLine(IEnumerable<BoardCardViewModel> all)
    {
        _waiting = [.. all
            .Where(static c => !c.IsDoneColumn && c.WantsYou)
            .OrderBy(Rank)
            .ThenBy(static c => Rank(c) is 0 or 2 ? -(c.WaitingSince?.UtcTicks ?? 0) : c.WaitingSince?.UtcTicks ?? long.MaxValue)
            .ThenBy(static c => c.Id, StringComparer.Ordinal)];
        Changed(
            nameof(FirstWaiting), nameof(HasWaiting), nameof(NobodyWaits), nameof(UrgentTitle), nameof(UrgentFailedTitle), nameof(UrgentReason), nameof(UrgentName),
            nameof(IsUrgentFailed), nameof(UrgentButtonText), nameof(HasMore), nameof(MoreText), nameof(MoreShortText), nameof(FactsText), nameof(FactsDetail), nameof(ShowsConnectOnLine));
    }

    private static int Rank(BoardCardViewModel card) =>
        card.AsksSomething ? 0
        : card.IsFailed ? 2
        : card.IsWaiting || card.IsPrBroken ? 1
        : 3;
}
