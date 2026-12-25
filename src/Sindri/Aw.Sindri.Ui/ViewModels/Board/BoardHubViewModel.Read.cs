using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's reads (<see cref="BoardHubViewModel"/>, continued): the list of boards, then the picked one with its cards and radar, drawn only when it changed.</summary>
internal sealed partial class BoardHubViewModel
{
    private int _asked;   // counts the board answers asked for, by a read or by the session beat, in the order they were asked
    private int _answered;   // the newest of them that was shown: an answer up to it is dropped
    private int _bound;   // the same for the bindings, which the session beat doesn't read

    /// <summary>Reads the boards, then the picked one (the first one until a pick, or when the picked one is gone) with its cards and radar. An answer asked for before this call never shows after it, so the owner's own write stays.</summary>
    /// <param name="url">The API's base URL.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that ends when the board is shown.</returns>
    internal Task Refresh(Uri url, CancellationToken cancellationToken)
    {
        _url = url;
        DropOlderAnswers();
        return Read(url, cancellationToken);
    }

    private void DropOlderAnswers()
    {
        _reads++;
        _answered = _bound = ++_asked;
    }

    private async Task Read(Uri url, CancellationToken cancellationToken)
    {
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
        var asked = ++_asked;
        var boardTask = ReadBoard(url, board, cancellationToken);
        var bindingsTask = _api.ListBoardBindings(url, board, cancellationToken);
        var workflowsTask = LoadAvailableWorkflowsForQuickActionsAsync(url, cancellationToken);
        var one = await boardTask.ConfigureAwait(true);
        if (one.IsSuccess && one.Value.Board is { } composed)
        {
            // why: every event asks for a new read, so a good answer shows even when a newer one is on its way (issue 5997)
            if (asked > _answered && string.Equals(board, _board, StringComparison.Ordinal))
            {
                _answered = asked;
                _boardCache[composed.Board.Id] = composed;
                Show(composed);
                LoadQuestions(url);
                FollowDecision();
            }

            ApplyLoadedBindings(board, asked, await bindingsTask.ConfigureAwait(true));
            await workflowsTask.ConfigureAwait(true);
            return;
        }

        if (read != _reads)
        {
            return;   // the newer read says whether the board is gone or can't be read
        }

        if (one.IsError)
        {
            Failed(one.Error);
        }
        else
        {
            _ = _boardCache.Remove(board);
            _ = _bindingsCache.Remove(board);
            ShowNone();   // the board went between the two reads
        }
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
        _radarStale = false;
        NeedsTick = false;
        (HasBoard, BoardName, CardsText, PrOnlyText, ShowsConnect, SourceText) = (false, string.Empty, string.Empty, string.Empty, false, string.Empty);
        Changed(
            nameof(LeftBehind), nameof(LeftBehindText), nameof(LeftBehindName), nameof(IsRadarMuted), nameof(VisibleCards), nameof(ShowsRadarEmpty), nameof(IsStale), nameof(ShowsRadarPill),
            nameof(HasSidebarAgents), nameof(ShowsNoLiveAgents), nameof(RepoPillText), nameof(HasRepoPill));
    }

    /// <summary>True when the "PRs left behind" pill shows: GitHub is connected and its last sync didn't fail.</summary>
    public bool ShowsRadarPill => !ShowsConnect && !_radarStale;

    // the filter the owner turned on waits while the radar is out of date
    private bool FiltersLeftBehind => IsRadarOn && !_radarStale;

    private bool _radarStale;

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
        var (cards, prOnly) = CardsOf(composed);
        PruneRemovedCards(cards);
        ShowRemoved(composed.Removed);
        ShowSource(composed.Github);
        cards.ForEach(c => c.SetRadarStale(_radarStale));
        ShowColumns(composed.Board.Columns ?? [], cards);
        ShowFinished(composed);
        ShowBuckets(cards);
        LeftBehind = _radarStale ? 0 : composed.LeftBehind;
        (BoardName, CardsText, PrOnlyText) = (BoardText.Clean(composed.Board.Name), Labels.BoardCards(cards.Count), Labels.BoardPrOnlyCount(prOnly));
        HasBoard = true;
        RecomputeStripMetrics();
        SyncDetailChat(SelectedCard);
        _ = LoadReplies(CancellationToken.None);
        Changed(nameof(LeftBehind), nameof(LeftBehindText), nameof(LeftBehindName), nameof(IsRadarMuted), nameof(VisibleCards), nameof(ShowsRadarEmpty), nameof(ShowsRadarPill), nameof(IsStale));
        RefreshLinkPr();
    }

    // every card the board shows, and how many of them are only a pull request
    private (List<BoardCardViewModel> Cards, int PrOnly) CardsOf(ComposedBoardView composed)
    {
        var prOnly = (composed.PrOnly ?? []).Select(Card).ToList();
        var sessionOnly = (composed.SessionOnly ?? []).Select(Card).ToList();
        List<BoardCardViewModel> cards = [.. (composed.Cards ?? []).Select(Card), .. prOnly, .. sessionOnly];
        NameTwins(cards);
        return (cards, prOnly.Count);
    }

    // The board's own columns in its order, then any column only a card names (a PR-only card's "In Review" or "Drafts" on a board without one). A column already drawn stays, with its scroll position.
    private void ShowColumns(IReadOnlyList<string> named, List<BoardCardViewModel> cards)
    {
        var columns = new List<BoardColumnViewModel>();
        foreach (var name in named.Concat(cards.Select(static c => c.Column)).Distinct(StringComparer.Ordinal))
        {
            var column = Columns.FirstOrDefault(c => string.Equals(c.Key, name, StringComparison.Ordinal)) ?? new BoardColumnViewModel(name);
            column.Show(cards.Where(c => string.Equals(c.Column, name, StringComparison.Ordinal)), FiltersLeftBehind, FilterQuery);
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
        var usable = github is { Usable: true };

        // why: a source that synced once stays "usable" after a later sync fails (#5972); the time cap is not a failure
        _radarStale = github is { Usable: true, LastCode: { } code } && !string.Equals(code, Labels.ContextCapCode, StringComparison.Ordinal);
        ShowsConnect = !usable;
        SourceText = github is null || (usable && !_radarStale) ? string.Empty : Labels.BoardGithubStale(github.LastCode);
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

        var focused = await _api.FocusRex(url, block, cancellationToken).ConfigureAwait(true);
        return focused.IsError ? focused.Error : null;
    }

    private async Task<Error?> FocusRexSession(string session, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return null;
        }

        var focused = await _api.FocusRexSession(url, session, cancellationToken).ConfigureAwait(true);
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
