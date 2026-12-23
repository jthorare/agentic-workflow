using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's reads (<see cref="BoardHubViewModel"/>, continued): the list of boards, then the picked one with its cards and radar, drawn only when it changed.</summary>
internal sealed partial class BoardHubViewModel
{
    /// <summary>Reads the boards, then the picked one (the first one until a pick, or when the picked one is gone) with its cards and radar.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the board is shown.</returns>
    internal async Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        var read = ++_reads;
        var listed = await _api.ListBoards(url, cancellationToken).ConfigureAwait(true);
        if (read != _reads)
        {
            return;   // a newer read was asked for since: its answer is the one to show
        }

        if (listed.IsError)
        {
            Failed(listed.Error);
            return;
        }

        if (ListBoards(listed.Value.Boards ?? []) is not { } board)
        {
            ShowNone();
            return;
        }

        await ReadOne(url, board, read, cancellationToken).ConfigureAwait(true);
    }

    private async Task ReadOne(Uri url, string board, int read, CancellationToken cancellationToken)
    {
        var boardTask = _api.GetBoard(url, board, cancellationToken);
        var bindingsTask = _api.ListBoardBindings(url, board, cancellationToken);
        var one = await boardTask.ConfigureAwait(true);
        if (read != _reads)
        {
            return;
        }

        if (one.IsError)
        {
            Failed(one.Error);
            return;
        }

        if (one.Value.Board is not { } composed)
        {
            _ = _boardCache.Remove(board);
            _ = _bindingsCache.Remove(board);
            ShowNone();   // the board went between the two reads
            return;
        }

        _boardCache[composed.Board.Id] = composed;
        Show(composed);
        var bindings = await bindingsTask.ConfigureAwait(true);
        ApplyLoadedBindings(board, read, bindings);
        await LoadAvailableWorkflowsForQuickActionsAsync(url, board, read, cancellationToken).ConfigureAwait(true);
    }

    // The last good board stays under the failed text; with none drawn, or another board's cards drawn, the failure is the page.
    private void Failed(Error error)
    {
        if (!string.Equals(_drawn, _board, StringComparison.Ordinal))
        {
            Clear();
        }

        IsReading = false;
        (IsFailed, IsEmpty, FailedText) = (!HasBoard, false, Labels.BoardFailed(error));
    }

    private void ShowNone()
    {
        Clear();
        (IsReading, IsFailed, FailedText, IsEmpty) = (false, false, string.Empty, true);
    }

    private void Clear()
    {
        (_drawn, _shown) = (null, null);
        _boardColumns = [];
        RepoPillText = string.Empty;
        ClearActiveProjectKey();
        CloseDetail();
        ClosePeek();
        ClearSettings();
        _cards.Clear();
        ClearRemoved();
        Columns.Clear();
        AvailableColumns.Clear();
        Buckets.Clear();
        SidebarAgents.Clear();
        LeftBehind = 0;
        HasActiveWorkflowRun = false;
        (HasBoard, BoardName, CardsText, PrOnlyText, ShowsConnect, SourceText) = (false, string.Empty, string.Empty, string.Empty, false, string.Empty);
        Changed(
            nameof(LeftBehind), nameof(LeftBehindText), nameof(LeftBehindName), nameof(IsRadarMuted), nameof(VisibleCards), nameof(ShowsRadarEmpty), nameof(IsStale),
            nameof(HasSidebarAgents), nameof(ShowsNoLiveAgents), nameof(RepoPillText), nameof(HasRepoPill));
    }

    private void Show(ComposedBoardView composed)
    {
        (IsReading, IsFailed, IsEmpty, FailedText) = (false, false, false, string.Empty);
        var signature = BoardSignature.Of(composed);
        if (HasBoard && string.Equals(signature, _shown, StringComparison.Ordinal))
        {
            return;
        }

        if (!string.Equals(_drawn, composed.Board.Id, StringComparison.Ordinal))
        {
            Clear();   // another board: none of the last one's cards and columns stay
        }

        (_drawn, _shown) = (composed.Board.Id, signature);
        _boardColumns = composed.Board.Columns ?? [];
        BoardAutoMove = composed.Board.AutoMove;
        RepoPillText = BoardText.Clean(composed.Board.Repo);
        _boardRepo = composed.Board.Repo;
        SetActiveProjectKey(composed.Board.Assignee is null ? composed.Board.ProjectKey : BoardProjectChoice.AssignedKey);
        ShowAssignment(composed);
        var prOnly = (composed.PrOnly ?? []).Select(Card).ToList();
        var sessionOnly = (composed.SessionOnly ?? []).Select(Card).ToList();
        List<BoardCardViewModel> cards = [.. (composed.Cards ?? []).Select(Card), .. prOnly, .. sessionOnly];
        PruneRemovedCards(cards);
        ShowRemoved(composed.Removed);
        ShowSource(composed.Github);
        ShowColumns(composed.Board.Columns ?? [], cards);
        ShowBuckets(cards);
        LeftBehind = composed.LeftBehind;
        (BoardName, CardsText, PrOnlyText) = (BoardText.Clean(composed.Board.Name), Labels.BoardCards(cards.Count), Labels.BoardPrOnlyCount(prOnly.Count));
        HasBoard = true;
        RecomputeStripMetrics();
        SyncDetailChat(SelectedCard);
        _ = LoadReplies(CancellationToken.None);
        Changed(nameof(LeftBehind), nameof(LeftBehindText), nameof(LeftBehindName), nameof(IsRadarMuted), nameof(VisibleCards), nameof(ShowsRadarEmpty), nameof(IsStale));
    }

    private void PruneRemovedCards(List<BoardCardViewModel> cards)
    {
        foreach (var gone in _cards.Values.Except(cards).ToList())
        {
            if (ReferenceEquals(SelectedCard, gone))
            {
                CloseDetail();
            }

            if (ReferenceEquals(PeekCard, gone))
            {
                ClosePeek();
            }

            _ = _cards.Remove((gone.CardKind, gone.Id));
        }
    }

    // A card already drawn is updated in place, so its note, its focus and an open popover stay when something else on the board changes.
    private BoardCardViewModel Card(BoardCardView served)
    {
        if (!_cards.TryGetValue((0, served.Card.Id), out var card))
        {
            return _cards[(0, served.Card.Id)] = new BoardCardViewModel(served, _ports);
        }

        card.Update(served);
        return card;
    }

    private BoardCardViewModel Card(BoardPrOnlyCardView served)
    {
        if (!_cards.TryGetValue((1, served.Pr.Pr), out var card))
        {
            return _cards[(1, served.Pr.Pr)] = new BoardCardViewModel(served, _ports);
        }

        card.Update(served);
        return card;
    }

    private BoardCardViewModel Card(BoardSessionOnlyCardView served)
    {
        if (!_cards.TryGetValue((2, served.Id), out var card))
        {
            return _cards[(2, served.Id)] = new BoardCardViewModel(served, _ports);
        }

        card.Update(served);
        return card;
    }

    // The board's own columns in its order, then any column only a card names (a PR-only card's "In Review" or "Drafts" on a board without one). A column already drawn stays, with its scroll position.
    private void ShowColumns(IReadOnlyList<string> named, List<BoardCardViewModel> cards)
    {
        var columns = new List<BoardColumnViewModel>();
        foreach (var name in named.Concat(cards.Select(static c => c.Column)).Distinct(StringComparer.Ordinal))
        {
            var column = Columns.FirstOrDefault(c => string.Equals(c.Key, name, StringComparison.Ordinal)) ?? new BoardColumnViewModel(name);
            column.Show(cards.Where(c => string.Equals(c.Column, name, StringComparison.Ordinal)), IsRadarOn, FilterQuery);
            columns.Add(column);
        }

        Patch.To(Columns, columns);
        Patch.To(AvailableColumns, [.. columns.Select(static c => c.Key)]);
        SyncOutcomeChoices();
        ApplyColumnBadges();
        RefreshCardQuickActions();
    }

    // The buckets that hold a PR the radar counts, in the buckets' own order; a bucket this build doesn't know comes last, named by its word.
    private void ShowBuckets(List<BoardCardViewModel> cards)
    {
        var left = cards.Where(static c => c.IsLeftBehind).Select(static c => c.Bucket).OfType<BoardBucket>().ToList();
        Buckets.Clear();
        foreach (var bucket in BoardBucket.All.Concat(left).DistinctBy(static b => b.Key, StringComparer.Ordinal))
        {
            var count = left.Count(b => string.Equals(b.Key, bucket.Key, StringComparison.Ordinal));
            if (count > 0)
            {
                Buckets.Add(new BoardChip(Labels.BoardBucketCount(bucket.Label, count), bucket.Tone, bucket.Glyph));
            }
        }
    }

    // No GitHub source, or one that can't be used: the call to action, with why when there is a source. It takes the place of the pill, the only control that turns the filter off, so the filter goes off.
    private void ShowSource(BoardSourceView? github)
    {
        ShowsConnect = github is not { Usable: true };
        SourceText = github is { Usable: false } ? Labels.BoardGithubStale(github.LastCode) : string.Empty;
        if (ShowsConnect)
        {
            SetRadar(on: false);
        }
    }

    private async Task<Error?> FocusRex(string block, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return null;
        }

        var focused = await _api.FocusRexOnce(url, block, cancellationToken).ConfigureAwait(true);
        return focused.IsError ? focused.Error : null;
    }

    private async Task<Error?> FocusRexSession(string session, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return null;
        }

        var focused = await _api.FocusRexSessionOnce(url, session, cancellationToken).ConfigureAwait(true);
        return focused.IsError ? focused.Error : null;
    }

    private void CancelFollowUpRefresh()
    {
        _followUpCts?.Cancel();
        _followUpCts?.Dispose();
        _followUpCts = null;
    }

    // why: bound workflow dispatch happens asynchronously after a card move or manual run start; a single short follow-up refresh surfaces the new run status right away.
    private void ScheduleFollowUpRefresh(Uri url)
    {
        CancelFollowUpRefresh();
        var cts = new CancellationTokenSource();
        _followUpCts = cts;
        _ = RunFollowUpRefreshAsync(url, cts);
    }

    private async Task RunFollowUpRefreshAsync(Uri url, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(1500), PeekTerminal.Clock, cts.Token).ConfigureAwait(true);
            if (!cts.IsCancellationRequested && ReferenceEquals(_followUpCts, cts))
            {
                await Refresh(url, cts.Token).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException)
        {
            // superseded or disposed
        }
    }
}
