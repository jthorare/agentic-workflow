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

    /// <summary>Scrolls the board to a card by its id, when wired by the view.</summary>
    internal Action<string>? RevealCard { get; set; }

    /// <summary>Clears the live filter query.</summary>
    internal void ClearFilter() => FilterQuery = string.Empty;

    private readonly HashSet<string> _addingCards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Opens the "+ Add card" form of one column and reads the agents its card can start with.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the agents are listed.</returns>
    internal async Task BeginAddCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        column.BeginAddCard();
        if (_url is not { } url || _board is not { } board)
        {
            return;
        }

        // why: without an answer the form works as it did before the list, and starts the plain agent
        var read = await _api.ListBoardAgents(url, board, cancellationToken).ConfigureAwait(true);
        if (read.IsSuccess)
        {
            column.OfferAgents(read.Value.Agents ?? []);
        }
    }

    /// <summary>Submits the inline "+ Add card" form for one column.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the card is added.</returns>
    internal Task SubmitAddCard(BoardColumnViewModel column, CancellationToken cancellationToken) => AddCard(column, cancellationToken);

    /// <summary>Adds the card of the form and starts its agent, which reads the card.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends when the start call finishes.</returns>
    internal async Task AddAndStartCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        var agent = column.NamedAgent;   // before the add, which empties the form
        if (await AddCard(column, cancellationToken).ConfigureAwait(true) is not { } added)
        {
            return;
        }

        // why: a newer board read may be on its way, or the board doesn't draw this card, so the answer of the add stands in for it
        var card = _cards.TryGetValue((0, added.Card.Id), out var drawn) ? drawn : Undrawn(added.Card);
        if (agent is not null)
        {
            _agentChoices[added.Card.Id] = agent;   // a refused start is pressed again on the opened card, whose list shows the same agent
        }

        await card.Start(cancellationToken, say: added.Say, agent: agent).ConfigureAwait(true);
    }

    private BoardCardViewModel Undrawn(BoardCardRowView row)
    {
        var card = new BoardCardViewModel(new BoardCardView(row), _ports);
        card.SetQuickActionContext(QuickActionContext());
        return _cards[(0, row.Id)] = card;
    }

    // the card, when the server stored it and its notes hold the text, and what a start of it says
    private async Task<(BoardCardRowView Card, string Say)?> AddCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        var message = NewCardMessage.Of(column.NewCardTitle, Repo);
        if (message.Title.Length == 0 || _board is not { } boardId || !_addingCards.Add(column.Key))
        {
            return null;
        }

        try
        {
            column.AddProblem = string.Empty;
            if (message.TooLong)
            {
                column.AddProblem = Labels.BoardAddCardTooLong;
                return null;
            }

            if (_url is not { } url)
            {
                CommitLocalCard(column, message);
                return null;
            }

            return await StoreCard(url, boardId, column, message, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _addingCards.Remove(column.Key);
        }
    }

    private async Task<(BoardCardRowView Card, string Say)?> StoreCard(Uri url, string boardId, BoardColumnViewModel column, NewCardMessage message, CancellationToken cancellationToken)
    {
        if ((UnfinishedCard(column, boardId, message.Title) ?? await PostCard(url, boardId, column, message, cancellationToken).ConfigureAwait(true)) is not var (card, existing))
        {
            return null;
        }

        var notes = NotesWith(card.Notes, message.Notes);
        var why = notes is null ? null : await WriteNotes(url, card.Id, notes, cancellationToken).ConfigureAwait(true);
        if (why is null)
        {
            column.CancelAddCard();
        }
        else
        {
            column.Unfinished = (boardId, message.Title, card, existing);
        }

        await Refresh(url, cancellationToken).ConfigureAwait(true);
        if (why is not null)
        {
            column.AddProblem = why;
            return null;
        }

        RevealCard?.Invoke(card.Id);

        // why: an agent the card had before knows nothing of new notes; a new card's first message holds them
        return (card, existing && notes is not null ? Labels.BoardNotesAdded : string.Empty);
    }

    // why: a second press must not make a second card, and must not write over notes the card got in between
    private (BoardCardRowView Card, bool Existing)? UnfinishedCard(BoardColumnViewModel column, string boardId, string title) =>
        column.Unfinished is { } held && string.Equals(held.Board, boardId, StringComparison.Ordinal) && string.Equals(held.Title, title, StringComparison.Ordinal)
            ? (held.Card with { Notes = _cards.TryGetValue((0, held.Card.Id), out var drawn) ? drawn.Notes : held.Card.Notes }, held.Existing)
            : null;

    private async Task<(BoardCardRowView Card, bool Existing)?> PostCard(Uri url, string boardId, BoardColumnViewModel column, NewCardMessage message, CancellationToken cancellationToken)
    {
        var added = await _api.AddBoardCard(url, new AddBoardCardBody(boardId, message.Title, column.Key, TitleMayNameIssue: true), cancellationToken).ConfigureAwait(true);
        if (added.IsError)
        {
            if (added.Error.IsNotFound())
            {
                CommitLocalCard(column, message);   // server predates POST /sindri/board-cards (#5465): keep responsive in-session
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

        // why: a card the server found as asked, or one written to before, was there; a new one is changed and at its first version
        return added.Value.Card is { } stored ? (stored, !added.Value.Changed || stored.Version > 1) : null;
    }

    // what the notes become with the pasted lines under them; null when there is nothing to write
    private static string? NotesWith(string? old, string? added) =>
        added is null || string.Equals(old, added, StringComparison.Ordinal) || old?.EndsWith("\n\n" + added, StringComparison.Ordinal) == true
            ? null
            : string.IsNullOrEmpty(old) ? added : old + "\n\n" + added;

    // the line that says why the notes were not written, or null
    private async Task<string?> WriteNotes(Uri url, string card, string notes, CancellationToken cancellationToken)
    {
        if (notes.Length > NewCardMessage.MaxNotes)
        {
            return Labels.BoardNotesFull;
        }

        var saved = await _api.SetBoardCardDetails(url, new SetBoardCardDetailsBody(card, notes, Priority: null, Due: null, Labels: null), cancellationToken).ConfigureAwait(true);
        return saved.IsError ? Labels.BoardActionFailed("add the notes", saved.Error) + " " + Labels.BoardNothingStarted : null;
    }

    private void CommitLocalCard(BoardColumnViewModel column, NewCardMessage message)
    {
        column.CancelAddCard();
        var id = "crd_local_" + Guid.NewGuid().ToString("N")[..8];
        var card = new BoardCardViewModel(new BoardCardView(new BoardCardRowView(id, column.Key, message.Title, Version: 1, Notes: message.Notes)), _ports);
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
