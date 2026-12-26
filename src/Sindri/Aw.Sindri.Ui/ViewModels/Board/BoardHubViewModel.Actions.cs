using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The top line's counts, live search filter, and card mutations (<see cref="BoardHubViewModel"/>, continued): inline "+ Add card", move column, and live Hands-off toggle.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Live search query typed into the top line's Filter box; filters every column immediately.</summary>
    public string FilterQuery
    {
        get;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(field, next, StringComparison.Ordinal))
            {
                return;
            }

            Set(ref field, next);
            ApplyFilters();
            Changed(nameof(HasFilterQuery), nameof(VisibleCards), nameof(ShowsRadarEmpty));
        }
    } = string.Empty;

    /// <summary>True when a non-empty filter query is active.</summary>
    public bool HasFilterQuery => !string.IsNullOrWhiteSpace(FilterQuery);

    /// <summary>Number of cards with an active running agent session.</summary>
    public int RunningCount { get; private set; }

    /// <summary>Number of cards waiting on the owner or left behind.</summary>
    public int NeedsYouCount { get; private set; }

    /// <summary>Number of non-Done cards on the board.</summary>
    public int OpenCount { get; private set; }

    /// <summary>Number of open PRs on the board.</summary>
    public int OpenPrCount { get; private set; }

    /// <summary>Number of failing/conflicting PRs on the board.</summary>
    public int FailingPrCount { get; private set; }

    /// <summary>"6 PRs open · 1 failing" or "2 PRs open".</summary>
    public string PrSummaryText => Labels.BoardPrSummary(OpenPrCount, FailingPrCount);

    /// <summary>True when the board has at least one open PR.</summary>
    public bool HasOpenPrs => OpenPrCount > 0;

    /// <summary>True when at least one open PR is failing.</summary>
    public bool HasFailingPrs => FailingPrCount > 0;

    /// <summary>The active board's GitHub repo pill text, or empty for a local board.</summary>
    public string RepoPillText { get; private set; } = string.Empty;

    /// <summary>True when the active board is linked to a repo.</summary>
    public bool HasRepoPill => RepoPillText.Length > 0;

#pragma warning disable CA1822, MA0041 // fixed words are properties because the view binds them
    /// <summary>Filter search box placeholder.</summary>
    public string FilterPrompt => Labels.BoardFilterPrompt;

    /// <summary>Filter search box accessible name.</summary>
    public string FilterName => Labels.BoardFilterName;

    /// <summary>"auto-move" pill text.</summary>
    public string AutoMoveText => Labels.BoardAutoMove;
#pragma warning restore CA1822, MA0041

    /// <summary>Clears the live filter query.</summary>
    internal void ClearFilter() => FilterQuery = string.Empty;

    private readonly HashSet<string> _addingCards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Submits the inline "+ Add card" form for one column.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the card is added.</returns>
    internal Task SubmitAddCard(BoardColumnViewModel column, CancellationToken cancellationToken) => AddCard(column, start: false, cancellationToken);

    /// <summary>Adds the card of the form and starts its agent with the message.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends when the start call finishes.</returns>
    internal async Task AddAndStartCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        if (await AddCard(column, start: true, cancellationToken).ConfigureAwait(true) is { } added && _cards.GetValueOrDefault((0, added)) is { } card)
        {
            await card.Start(cancellationToken).ConfigureAwait(true);
        }
    }

    // the new card's id, when the server stored one
    private async Task<string?> AddCard(BoardColumnViewModel column, bool start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        var message = NewCardMessage.Of(column.NewCardTitle, start);
        if (message.Title.Length == 0 || _board is not { } boardId || !_addingCards.Add(column.Key))
        {
            return null;
        }

        try
        {
            if (message.TooLong)
            {
                FailedText = Labels.BoardAddCardTooLong;
                return null;
            }

            if (_url is not { } url)
            {
                CommitLocalCard(column, message.Title);
                return null;
            }

            return await StoreCard(url, boardId, column, message, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _addingCards.Remove(column.Key);
        }
    }

    // why: Sindri never tells an agent to read notes that do not hold this message, so such a message stays in the box
    private async Task<string?> StoreCard(Uri url, string boardId, BoardColumnViewModel column, NewCardMessage message, CancellationToken cancellationToken)
    {
        if ((UnfinishedCard(column, message.Title) ?? await PostCard(url, boardId, column, message, cancellationToken).ConfigureAwait(true)) is not { } card)
        {
            return null;
        }

        var (kept, error) = await KeepNotes(url, card, message, cancellationToken).ConfigureAwait(true);
        var starts = message.Start && (kept || message.FitsOneWake);
        CloseOrKeep(column, message, card, done: kept || starts, starts);
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        if (WhyNotKept(kept, error, message, starts) is { } why)
        {
            FailedText = why;
        }

        return starts || kept ? card.Id : null;
    }

    private void CloseOrKeep(BoardColumnViewModel column, NewCardMessage message, BoardCardRowView card, bool done, bool starts)
    {
        if (starts)
        {
            _firstWords[card.Id] = message.WakeText;
        }

        if (done)
        {
            column.CancelAddCard();
        }
        else
        {
            column.Unfinished = (message.Title, card);
        }
    }

    // why: a second press must not make a second card, and must not replace notes the card got in between
    private BoardCardRowView? UnfinishedCard(BoardColumnViewModel column, string title) =>
        column.Unfinished is { } held && string.Equals(held.Title, title, StringComparison.Ordinal) && _cards.GetValueOrDefault((0, held.Card.Id)) is { } now
            ? held.Card with { Notes = now.Notes }
            : null;

    private async Task<BoardCardRowView?> PostCard(Uri url, string boardId, BoardColumnViewModel column, NewCardMessage message, CancellationToken cancellationToken)
    {
        var added = await _api.AddBoardCard(url, new AddBoardCardBody(boardId, message.Title, column.Key, TitleMayNameIssue: true), cancellationToken).ConfigureAwait(true);
        if (added.IsError)
        {
            if (added.Error.IsNotFound())
            {
                CommitLocalCard(column, message.Title);   // server predates POST /sindri/board-cards (#5465): keep responsive in-session
                return null;
            }

            FailedText = Labels.BoardActionFailed("add the card", added.Error);
            return null;
        }

        if (added.Value.Card is null)
        {
            column.CancelAddCard();
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }

        return added.Value.Card;
    }

    // why: notes a card already has are not replaced: a pasted issue key may answer a card that has them
    private async Task<(bool Kept, Error? Error)> KeepNotes(Uri url, BoardCardRowView card, NewCardMessage message, CancellationToken cancellationToken)
    {
        if (message.Notes is not { } notes || string.Equals(card.Notes, notes, StringComparison.Ordinal))
        {
            return (true, null);
        }

        if (!string.IsNullOrEmpty(card.Notes))
        {
            return (false, null);
        }

        var saved = await _api.SetBoardCardDetails(url, new SetBoardCardDetailsBody(card.Id, notes, Priority: null, Due: null, Labels: null), cancellationToken).ConfigureAwait(true);
        return saved.IsError ? (false, saved.Error) : (true, null);
    }

    // why: a card with notes of its own is no news when the whole message still goes to the agent
    private static string? WhyNotKept(bool kept, Error? error, NewCardMessage message, bool starts)
    {
        if (error is { } refused)
        {
            var failed = Labels.BoardActionFailed("add the notes", refused);
            return starts ? failed : failed + " " + Labels.BoardNothingStarted;
        }

        if (kept || starts)
        {
            return null;
        }

        return message.FitsOneWake ? Labels.BoardCardHasNotes : Labels.BoardCardHasNotesTooLong;
    }

    private void CommitLocalCard(BoardColumnViewModel column, string title)
    {
        column.CancelAddCard();
        var id = "crd_local_" + Guid.NewGuid().ToString("N")[..8];
        var card = new BoardCardViewModel(new BoardCardView(new BoardCardRowView(id, column.Key, title, Version: 1)), _ports);
        card.SetQuickActionContext(QuickActionContext());
        _cards[(0, id)] = card;
        column.Show([.. column.All, card], FiltersLeftBehind, FilterQuery);
        RecomputeStripMetrics();
    }

    private void ApplyFilters()
    {
        foreach (var column in Columns)
        {
            column.Filter(FiltersLeftBehind, FilterQuery);
        }

        _ = Finished.FilterAsync(FilterQuery, CancellationToken.None);
    }

    private void RecomputeStripMetrics()
    {
        var all = Columns.SelectMany(static c => c.All).ToList();
        RunningCount = all.Count(static c => c.IsActive && !c.IsDoneColumn);
        NeedsTick = all.Exists(static c => c.HasActiveRun || c.LineCounts);
        NeedsYouCount = all.Count(static c => !c.IsDoneColumn && c.WantsYou);
        OpenCount = all.Count(static c => !c.IsDoneColumn);
        OpenPrCount = all.Count(static c => c.HasPr && !c.IsDoneColumn);
        FailingPrCount = all.Count(static c => c.IsPrBroken);
        CardsText = Labels.BoardCards(all.Count);
        PrOnlyText = Labels.BoardPrOnlyCount(all.Count(static c => c.IsPrOnly));
        RebuildSidebarAgents(all);
        SyncSidebarBoardSelection(all.Count, NeedsYouCount);
        RefreshTopLine(all);
        Changed(
            nameof(RunningCount), nameof(NeedsYouCount), nameof(OpenCount),
            nameof(OpenPrCount), nameof(FailingPrCount), nameof(PrSummaryText), nameof(HasOpenPrs), nameof(HasFailingPrs),
            nameof(RepoPillText), nameof(HasRepoPill),
            nameof(VisibleCards), nameof(ShowsRadarEmpty));
    }
}
