using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>Clawban stats strip, live search filter, and card mutations (<see cref="BoardHubViewModel"/>, continued): inline "+ Add card", move column, live Hands-off toggle, and Start card.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Live search query typed into the strip's Filter box; filters every column immediately.</summary>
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

    /// <summary>"Running 2".</summary>
    public string RunningText => Labels.BoardRunning(RunningCount);

    /// <summary>True when at least one agent is running (blue highlight).</summary>
    public bool HasRunning => RunningCount > 0;

    /// <summary>Number of cards waiting on the owner or left behind.</summary>
    public int NeedsYouCount { get; private set; }

    /// <summary>"Needs you: 1".</summary>
    public string NeedsYouText => Labels.BoardNeedsYou(NeedsYouCount);

    /// <summary>True when at least one card needs the owner (amber highlight).</summary>
    public bool HasNeedsYou => NeedsYouCount > 0;

    /// <summary>Number of non-Done cards on the board.</summary>
    public int OpenCount { get; private set; }

    /// <summary>"10 open".</summary>
    public string OpenCountText => Labels.BoardOpenCount(OpenCount);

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

    /// <summary>Text of the chip on a board whose bindings form a circle.</summary>
    public string CirclesText => Labels.BoardCircles;
#pragma warning restore CA1822, MA0041

    /// <summary>Clears the live filter query.</summary>
    internal void ClearFilter() => FilterQuery = string.Empty;

    /// <summary>Selects the first card needing the owner (waiting or failed or left behind) and opens its Detail Panel.</summary>
    internal void JumpToFirstNeedsYou()
    {
        var target = Columns.SelectMany(static c => c.All).FirstOrDefault(static c => c.IsWaiting || c.IsFailed || c.IsLeftBehind);
        if (target is not null)
        {
            SelectCard(target);
        }
    }

    private readonly HashSet<string> _addingCards = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Submits the inline "+ Add card" form for one column.</summary>
    /// <param name="column">The column receiving the new card.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the card is added.</returns>
    internal async Task SubmitAddCard(BoardColumnViewModel column, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(column);
        var title = BoardText.Clean(column.NewCardTitle);
        if (title.Length == 0 || _board is not { } boardId || !_addingCards.Add(column.Key))
        {
            return;
        }

        try
        {
            if (_url is not { } url)
            {
                CommitLocalCard(column, title);
                return;
            }

            var added = await _api.AddBoardCard(url, boardId, title, column.Key, cancellationToken).ConfigureAwait(true);
            if (added.IsError)
            {
                if (added.Error.IsNotFound())
                {
                    CommitLocalCard(column, title);   // server predates POST /sindri/board-cards (#5465): keep responsive in-session
                    return;
                }

                FailedText = Labels.BoardActionFailed("add the card", added.Error);
                return;
            }

            column.CancelAddCard();
            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _ = _addingCards.Remove(column.Key);
        }
    }

    private void CommitLocalCard(BoardColumnViewModel column, string title)
    {
        column.CancelAddCard();
        var id = "crd_local_" + Guid.NewGuid().ToString("N")[..8];
        var card = new BoardCardViewModel(new BoardCardView(new BoardCardRowView(id, column.Key, title, Version: 1)), _ports);
        card.SetQuickActionContext(BuildQuickActionContext());
        _cards[(0, id)] = card;
        column.Show([.. column.All, card], IsRadarOn, FilterQuery);
        RecomputeStripMetrics();
    }

    private async Task<Error?> MoveCardAsync(BoardCardViewModel card, string targetColumn, CancellationToken cancellationToken)
    {
        if (!card.IsDraggable)
        {
            return null;
        }

        if (_url is not { } url)
        {
            ApplyLocalMove(card, targetColumn);
            return null;
        }

        var moved = await _api.MoveBoardCard(url, card.Id, targetColumn, card.Version > 0 ? card.Version : null, cancellationToken).ConfigureAwait(true);
        if (moved.IsError)
        {
            if (moved.Error.IsNotFound())
            {
                ApplyLocalMove(card, targetColumn);
                return null;
            }

            return moved.Error;
        }

        ApplyLocalMove(card, targetColumn, moved.Value.Card?.Version);
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        ScheduleFollowUpRefresh(url);
        return null;
    }

    private void ApplyLocalMove(BoardCardViewModel card, string targetColumn, long? version = null)
    {
        card.ApplyColumn(targetColumn, version);
        var all = Columns.SelectMany(static c => c.All).ToList();
        foreach (var col in Columns)
        {
            col.Show(all.Where(c => string.Equals(c.Column, col.Key, StringComparison.OrdinalIgnoreCase)), IsRadarOn, FilterQuery);
        }

        RecomputeStripMetrics();
    }

    private async Task<Error?> SetCardHandsOffAsync(BoardCardViewModel card, bool on, CancellationToken cancellationToken)
    {
        if (!card.IsDraggable)
        {
            return null;
        }

        if (_url is not { } url)
        {
            card.ApplyHandsOff(on);
            RecomputeStripMetrics();
            return null;
        }

        var changed = await _api.SetBoardCardHandsOff(url, card.Id, on, card.Version > 0 ? card.Version : null, cancellationToken).ConfigureAwait(true);
        if (changed.IsError)
        {
            if (changed.Error.IsNotFound())
            {
                card.ApplyHandsOff(on);
                RecomputeStripMetrics();
                return null;
            }

            return changed.Error;
        }

        card.ApplyHandsOff(on, changed.Value.Card?.Version);
        RecomputeStripMetrics();
        await Refresh(url, cancellationToken).ConfigureAwait(true);
        return null;
    }

    private async Task<Error?> StartCardAsync(BoardCardViewModel card, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return null;
        }

        try
        {
            // Board.Repo is a GitHub owner/name slug (not a local profile RepoName) and IssueKey is a short key (not a RecordKey);
            // keep the issue key in the item body so POST /sindri/items accepts every card without HTTP 400 validation failure.
            var body = card.HasIssue
                ? (card.HasNotes ? $"[{card.IssueKey}] {card.Notes}" : $"[{card.IssueKey}]")
                : (card.HasNotes ? card.Notes : null);
            var created = await _api.CreateItem(
                url,
                new CreateItemRequest(card.Title, Repo: null, Body: body, Link: null),
                cancellationToken).ConfigureAwait(true);
            if (created.IsError)
            {
                return created.Error;
            }

            card.FinishStarting();
            if (NextColumnKey(card.Column) is { } nextColumn)
            {
                return await MoveCardAsync(card, nextColumn, cancellationToken).ConfigureAwait(true);
            }

            return null;
        }
        finally
        {
            card.FinishStarting();
            RecomputeStripMetrics();
        }
    }

    private void ApplyFilters()
    {
        foreach (var column in Columns)
        {
            column.Filter(IsRadarOn, FilterQuery);
        }
    }

    private void RecomputeStripMetrics()
    {
        var all = Columns.SelectMany(static c => c.All).ToList();
        RunningCount = all.Count(static c => c.IsActive && !c.IsDoneColumn);
        NeedsYouCount = all.Count(static c => !c.IsDoneColumn && (c.IsWaiting || c.IsFailed || c.IsLeftBehind));
        OpenCount = all.Count(static c => !c.IsDoneColumn);
        OpenPrCount = all.Count(static c => c.HasPr && !c.IsDoneColumn);
        FailingPrCount = all.Count(static c => c.HasPr && !c.IsDoneColumn && c.IsFailed);
        CardsText = Labels.BoardCards(all.Count);
        PrOnlyText = Labels.BoardPrOnlyCount(all.Count(static c => c.IsPrOnly));
        RebuildSidebarAgents(all);
        SyncSidebarBoardSelection(all.Count, NeedsYouCount);
        Changed(
            nameof(RunningCount), nameof(RunningText), nameof(HasRunning),
            nameof(NeedsYouCount), nameof(NeedsYouText), nameof(HasNeedsYou),
            nameof(OpenCount), nameof(OpenCountText),
            nameof(OpenPrCount), nameof(FailingPrCount), nameof(PrSummaryText), nameof(HasOpenPrs), nameof(HasFailingPrs),
            nameof(RepoPillText), nameof(HasRepoPill),
            nameof(VisibleCards), nameof(ShowsRadarEmpty));
    }
}
