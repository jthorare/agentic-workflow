using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The board calls of the fake: settable boards (each as its read composes it), a read, write or Open in Rex that fails, each call recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<ComposedBoardView> _boards = [];
    private readonly Dictionary<string, List<BoardBindingRowView>> _boardBindings = new(StringComparer.Ordinal);
    private readonly List<string> _boardCalls = [];
    private readonly Dictionary<string, Task> _boardHolds = new(StringComparer.Ordinal);
    private int _createdBoards;
    private int _createdCards;
    private int _createdBindings;

    /// <summary>When set, ListBoards and GetBoard answer this error.</summary>
    public Error? BoardsError { get; set; }

    /// <summary>When set, FocusRex answers this refusal.</summary>
    public Error? FocusRexError { get; set; }

    /// <summary>When set, SyncRexWall answers this refusal.</summary>
    public Error? SyncWallError { get; set; }

    /// <summary>When set, SyncRexWall answers this result instead of the default one.</summary>
    public SyncRexWallResult? SyncWallResult { get; set; }

    /// <summary>When set, CreateBoard, AddBoardCard, MoveBoardCard, SetBoardCardHandsOff, SaveBoardBinding, SetBoardBindingState and SetBoardSettings answer this refusal.</summary>
    public Error? BoardWriteError { get; set; }

    /// <summary>When set, SyncBoardLinear answers this refusal.</summary>
    public Error? SyncLinearError { get; set; }

    /// <summary>When set, SyncBoardLinear answers this result instead of the default one.</summary>
    public SyncBoardLinearResult? SyncLinearResult { get; set; }

    /// <summary>When set, ListBoardBindings answers this error.</summary>
    public Error? BoardBindingsError { get; set; }

    /// <summary>The sentences ListBoardBindings answers about circles of bindings.</summary>
    public IReadOnlyList<string> BoardBindingCircles { get; set; } = [];

    /// <summary>Seeds column-to-workflow bindings for one board, replacing any prior ones.</summary>
    /// <param name="board">The board id.</param>
    /// <param name="bindings">The seeded bindings.</param>
    public void SeedBoardBindings(string board, params BoardBindingRowView[] bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        lock (_gate)
        {
            _boardBindings[board] = [.. bindings];
        }
    }

    /// <summary>Every board call, as 'list', 'get id', 'focus block', 'wall board', 'create-board name', 'add-card board|column|title', 'move-card card|column' or 'hands-off card|on'.</summary>
    public IReadOnlyList<string> BoardCallLog { get { lock (_gate) { return [.. _boardCalls]; } } }

    /// <summary>Makes the boards exist, replacing the ones there.</summary>
    /// <param name="boards">The boards, each with its cards and radar.</param>
    public void SeedBoards(params ComposedBoardView[] boards)
    {
        ArgumentNullException.ThrowIfNull(boards);
        lock (_gate)
        {
            _boards.Clear();
            _boards.AddRange(boards);
        }
    }

    /// <summary>Makes the next such call wait, after it has taken the answer served when it was asked; the calls after it answer at once.</summary>
    /// <param name="call">The call as the log names it: 'list', 'get id' or 'focus block'.</param>
    /// <param name="until">What it waits for.</param>
    public void HoldBoardCall(string call, Task until)
    {
        lock (_gate)
        {
            _boardHolds[call] = until;
        }
    }

    public Task<Result<BoardsView>> ListBoards(Uri api, CancellationToken cancellationToken) => Held("list", Boards(api, "list", board: null));

    public Task<Result<BoardsView>> GetBoard(Uri api, string board, CancellationToken cancellationToken) => Held("get " + board, FirstFinished(Boards(api, "get " + board, board), 2));

    public Task<Result<BoardsView>> GetBoard(Uri api, string board, int finished, CancellationToken cancellationToken)
    {
        var call = string.Create(CultureInfo.InvariantCulture, $"get {board} finished {finished}");
        return Held(call, FirstFinished(Boards(api, call, board), finished));
    }

    // as the server does: a read sends the newest finished cards it was asked for, and counts them all
    private static Result<BoardsView> FirstFinished(Result<BoardsView> read, int take) =>
        read.IsSuccess && read.Value.Board is { Finished: { } finished } board ? read.Value with { Board = board with { Finished = [.. finished.Take(take)] } } : read;

    public Task<Result<FocusRexResult>> FocusRex(Uri api, string block, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _boardCalls.Add("focus " + block);
        }

        if (NotReceived<FocusRexResult>(api) is { } unanswered)
        {
            return Held("focus " + block, unanswered);
        }

        return Held<FocusRexResult>("focus " + block, FocusRexError is { } refused ? refused : new FocusRexResult(block, "rex-session"));
    }

    public Task<Result<FocusRexResult>> FocusRexSession(Uri api, string session, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _boardCalls.Add("focus-session " + session);
        }

        if (NotReceived<FocusRexResult>(api) is { } unanswered)
        {
            return Held("focus-session " + session, unanswered);
        }

        return Held<FocusRexResult>("focus-session " + session, FocusRexError is { } refused ? refused : new FocusRexResult("blk_" + session, "rex-session"));
    }

    /// <summary>What GetMate and RestartMate answer: stopped until a restart.</summary>
    public MateStatusView MateStatus { get; set; } = new("stopped", "snd-mate", ForwarderPort: null, "sindri-launch", Attach: null);

    /// <summary>When set, RestartMate answers this refusal and the Mate stays stopped.</summary>
    public Error? RestartMateError { get; set; }

    /// <summary>The token the last RestartMate call carried; a test checks it was not cancelled.</summary>
    public CancellationToken LastRestartMateToken { get; private set; }

    /// <summary>The Mate calls made, in order: 'mate' and 'mate restart'.</summary>
    public IReadOnlyList<string> MateCalls
    {
        get
        {
            lock (_gate)
            {
                return [.. _boardCalls.Where(static c => c.StartsWith("mate", StringComparison.Ordinal))];
            }
        }
    }

    public Task<Result<MateStatusView>> GetMate(Uri api, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _boardCalls.Add("mate");
        }

        return Held<MateStatusView>("mate", MateStatus);
    }

    /// <inheritdoc />
    public Task<Result<MateStatusView>> StartMate(Uri api, CancellationToken cancellationToken) => RestartMate(api, cancellationToken);

    public Task<Result<MateStatusView>> RestartMate(Uri api, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _boardCalls.Add("mate restart");
            LastRestartMateToken = cancellationToken;
            if (RestartMateError is null)
            {
                MateStatus = new MateStatusView("running", "snd-mate", 4242, "sindri-launch", "tmux -L sindri-launch attach -t snd-mate");
            }
        }

        return Held<MateStatusView>("mate restart", RestartMateError is { } refused ? refused : MateStatus);
    }

    /// <summary>When set, RestoreRexWall answers this result instead of the default one.</summary>
    public RestoreRexWallResult? RestoreWallResult { get; set; }

    public Task<Result<RestoreRexWallResult>> RestoreRexWall(Uri api, string board, CancellationToken cancellationToken)
    {
        var key = $"wall {board} --restore";
        lock (_gate)
        {
            _boardCalls.Add(key);
        }

        return Held<RestoreRexWallResult>(key, RestoreWallResult ?? new RestoreRexWallResult(board, ["block:1"], []));
    }

    public Task<Result<SyncRexWallResult>> SyncRexWall(Uri api, string board, bool rebuild, CancellationToken cancellationToken)
    {
        var key = rebuild ? $"wall {board} --rebuild" : $"wall {board}";
        lock (_gate)
        {
            _boardCalls.Add(key);
        }

        if (NotReceived<SyncRexWallResult>(api) is { } unanswered)
        {
            return Held(key, unanswered);
        }

        return Held<SyncRexWallResult>(
            key,
            SyncWallError is { } refused
                ? refused
                : SyncWallResult ?? new SyncRexWallResult(board, board + "-wall", ["claude-code/s1"], [], []));
    }

    public Task<Result<BoardCreatedResult>> CreateBoard(Uri api, string name, string? repo, string? projectKey, CancellationToken cancellationToken)
    {
        var call = projectKey is { Length: > 0 } ? $"create-board {name}|{projectKey}" : "create-board " + name;
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardCreatedResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardCreatedResult>(call, refused);
        }

        BoardRowView row;
        lock (_gate)
        {
            var id = string.Create(CultureInfo.InvariantCulture, $"brd_new_{++_createdBoards}");
            row = new BoardRowView(id, name, ["Backlog", "To Do", "In Progress", "In Review", "Done"], repo, projectKey);
            _boards.Add(new ComposedBoardView(row, [], [], LeftBehind: 0, Github: new BoardSourceView("github", Usable: true, LastSync: null, LastCode: null)));
        }

        return Held<BoardCreatedResult>(call, new BoardCreatedResult(row));
    }

    public Task<Result<SyncBoardLinearResult>> SyncBoardLinear(Uri api, string board, CancellationToken cancellationToken)
    {
        var call = "sync-linear " + board;
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<SyncBoardLinearResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (SyncLinearError is { } refused)
        {
            return Held<SyncBoardLinearResult>(call, refused);
        }

        var existing = _boards.FirstOrDefault(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal));
        var projectKey = existing?.Board.ProjectKey ?? "linear:project/00000000-0000-4000-8000-000000000001";
        return Held<SyncBoardLinearResult>(call, SyncLinearResult ?? new SyncBoardLinearResult(board, projectKey, Added: 2, Updated: 0, Skipped: 0, Total: 2));
    }

    public Task<Result<SyncBoardLinearResult>> AssignBoard(Uri api, string board, CancellationToken cancellationToken)
    {
        var call = "assign " + board;
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        return NotReceived<SyncBoardLinearResult>(api) is { } unanswered
            ? Held(call, unanswered)
            : Held<SyncBoardLinearResult>(call, SyncLinearResult ?? new SyncBoardLinearResult(board, ProjectKey: null, Added: 1, Updated: 0, Skipped: 0, Total: 1));
    }

    /// <summary>The bodies <see cref="AddBoardCard"/> was sent, in order.</summary>
    internal List<AddBoardCardBody> AddedCards { get; } = [];

    public Task<Result<BoardCardChangedResult>> AddBoardCard(Uri api, AddBoardCardBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        AddedCards.Add(body);
        var call = string.IsNullOrWhiteSpace(body.PrimaryPr)
            ? $"add-card {body.Board}|{body.Column ?? string.Empty}|{body.Title}"
            : $"add-card {body.Board}|{body.Column ?? string.Empty}|{body.Title}|{body.PrimaryPr}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardCardChangedResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardCardChangedResult>(call, refused);
        }

        lock (_gate)
        {
            return Held(call, UpsertFakeCard(body));
        }
    }

    private Result<BoardCardChangedResult> UpsertFakeCard(AddBoardCardBody body)
    {
        var index = _boards.FindIndex(b => string.Equals(b.Board.Id, body.Board, StringComparison.Ordinal));
        if (index < 0)
        {
            return new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board");
        }

        var current = _boards[index];
        var cards = (current.Cards ?? []).ToList();
        if (FindCardByPrimaryPr(cards, body.PrimaryPr) is { } existing)
        {
            return new BoardCardChangedResult(existing.Card);
        }

        var targetCol = body.Column ?? (current.Board.Columns is { Count: > 0 } cols ? cols[0] : "Backlog");
        var id = string.Create(CultureInfo.InvariantCulture, $"crd_new_{++_createdCards}");
        var (prOnlyList, promotedPrOnly) = TakePrOnlyCard(current.PrOnly, body.PrimaryPr);
        var row = new BoardCardRowView(id, targetCol, body.Title, PrimaryPr: body.PrimaryPr, Version: string.IsNullOrWhiteSpace(body.PrimaryPr) ? 1L : 2L);
        cards.Add(promotedPrOnly is not null
            ? new BoardCardView(row, promotedPrOnly.Pr, promotedPrOnly.Worktrees, promotedPrOnly.Sessions, promotedPrOnly.RexBlocks)
            : new BoardCardView(row));
        _boards[index] = current with { Cards = cards, PrOnly = prOnlyList };
        return new BoardCardChangedResult(row);
    }

    private static BoardCardView? FindCardByPrimaryPr(List<BoardCardView> cards, string? primaryPr) =>
        string.IsNullOrWhiteSpace(primaryPr)
            ? null
            : cards.FirstOrDefault(c => string.Equals(c.Card.PrimaryPr, primaryPr, StringComparison.OrdinalIgnoreCase));

    private static (List<BoardPrOnlyCardView> Remaining, BoardPrOnlyCardView? Removed) TakePrOnlyCard(IReadOnlyList<BoardPrOnlyCardView>? source, string? primaryPr)
    {
        var list = (source ?? []).ToList();
        if (string.IsNullOrWhiteSpace(primaryPr))
        {
            return (list, null);
        }

        var idx = list.FindIndex(p => string.Equals(p.Pr.Pr, primaryPr, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            return (list, null);
        }

        var removed = list[idx];
        list.RemoveAt(idx);
        return (list, removed);
    }

    internal List<LinkBoardCardBody> LinkedCards { get; } = [];

    public Task<Result<BoardCardChangedResult>> LinkBoardCard(Uri api, LinkBoardCardBody body, CancellationToken cancellationToken)
    {
        LinkedCards.Add(body);
        return Held<BoardCardChangedResult>("link " + body.Card, BoardWriteError is { } refused ? refused : new BoardCardChangedResult());
    }

    internal CardReplyDetailView CardReplies { get; set; } = new();

    internal Error? CardRepliesError { get; set; }

    public Task<Result<CardReplyDetailView>> GetCardReplies(Uri api, string card, CancellationToken cancellationToken) =>
        Task.FromResult<Result<CardReplyDetailView>>(CardRepliesError is { } failed ? failed : CardReplies);

    internal List<CardReplyBody> SentReplies { get; } = [];

    internal string ReplyOutcome { get; set; } = "delivered";

    public Task<Result<CardReplyResult>> ReplyToCard(Uri api, string card, CardReplyBody body, CancellationToken cancellationToken)
    {
        SentReplies.Add(body);
        return Task.FromResult<Result<CardReplyResult>>(ReplyError is { } refused ? refused : new CardReplyResult(body.ReplyId, ReplyOutcome));
    }

    internal Error? ReplyError { get; set; }

    public Task<Result<CardReplyResult>> ReleaseCardReply(Uri api, string card, CardReplyReleaseBody body, CancellationToken cancellationToken) =>
        Task.FromResult<Result<CardReplyResult>>(new CardReplyResult(body.ReplyId, "released"));

    internal List<CardWakeBody> Woken { get; } = [];

    public Task<Result<CardWakeResult>> WakeCardAgent(Uri api, CardWakeBody body, CancellationToken cancellationToken)
    {
        Woken.Add(body);
        return Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, "started"));
    }

    internal List<string> TakenBack { get; } = [];

    public string? TakenBackText { get; set; }

    public Task<Result<CardWakeCancelResult>> CancelCardWake(Uri api, CardWakeCancelBody body, CancellationToken cancellationToken)
    {
        TakenBack.Add(body.RequestId);
        return Task.FromResult<Result<CardWakeCancelResult>>(new CardWakeCancelResult(body.RequestId, "cancelled", TakenBackText));
    }

    public Task<Result<BoardCardChangedResult>> MoveBoardCard(Uri api, string card, string column, long? version, CancellationToken cancellationToken)
    {
        var call = $"move-card {card}|{column}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardCardChangedResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardCardChangedResult>(call, refused);
        }

        lock (_gate)
        {
            for (var i = 0; i < _boards.Count; i++)
            {
                var cards = (_boards[i].Cards ?? []).ToList();
                var cardIdx = cards.FindIndex(c => string.Equals(c.Card.Id, card, StringComparison.Ordinal));
                if (cardIdx < 0)
                {
                    continue;
                }

                var updated = cards[cardIdx].Card with { Column = column, Version = cards[cardIdx].Card.Version + 1 };
                cards[cardIdx] = cards[cardIdx] with { Card = updated };
                _boards[i] = _boards[i] with { Cards = cards };
                return Held<BoardCardChangedResult>(call, new BoardCardChangedResult(updated));
            }
        }

        return Held<BoardCardChangedResult>(call, new Error("SND-CARD-404", ErrorKind.NotFound, "no such card"));
    }

    public Task<Result<BoardCardChangedResult>> SetBoardCardArchived(Uri api, string card, bool archived, long? version, CancellationToken cancellationToken)
    {
        var call = $"{(archived ? "remove" : "restore")} {card}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardCardChangedResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        return BoardWriteError is { } refused
            ? Held<BoardCardChangedResult>(call, refused)
            : Held<BoardCardChangedResult>(call, new BoardCardChangedResult());
    }

    /// <summary>The detail saves received.</summary>
    public List<SetBoardCardDetailsBody> DetailSaves { get; } = [];

    public Task<Result<BoardCardChangedResult>> SetBoardCardDetails(Uri api, SetBoardCardDetailsBody body, CancellationToken cancellationToken)
    {
        var call = $"details {body.Card}";
        lock (_gate)
        {
            _boardCalls.Add(call);
            DetailSaves.Add(body);
        }

        return BoardWriteError is { } refused
            ? Held<BoardCardChangedResult>(call, refused)
            : Held<BoardCardChangedResult>(call, new BoardCardChangedResult(new BoardCardRowView(body.Card, "Todo", "saved")));
    }

    public Task<Result<BoardCardChangedResult>> SetBoardCardHandsOff(Uri api, string card, bool on, long? version, CancellationToken cancellationToken)
    {
        var call = $"hands-off {card}|{(on ? "on" : "off")}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardCardChangedResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardCardChangedResult>(call, refused);
        }

        lock (_gate)
        {
            for (var i = 0; i < _boards.Count; i++)
            {
                var cards = (_boards[i].Cards ?? []).ToList();
                var cardIdx = cards.FindIndex(c => string.Equals(c.Card.Id, card, StringComparison.Ordinal));
                if (cardIdx < 0)
                {
                    continue;
                }

                var updated = cards[cardIdx].Card with { HandsOff = on, Version = cards[cardIdx].Card.Version + 1 };
                cards[cardIdx] = cards[cardIdx] with { Card = updated };
                _boards[i] = _boards[i] with { Cards = cards };
                return Held<BoardCardChangedResult>(call, new BoardCardChangedResult(updated));
            }
        }

        return Held<BoardCardChangedResult>(call, new Error("SND-CARD-404", ErrorKind.NotFound, "no such card"));
    }

    public Task<Result<BoardBindingsListView>> ListBoardBindings(Uri api, string board, CancellationToken cancellationToken)
    {
        var call = "list-bindings " + board;
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (BoardBindingsError is { } failed)
        {
            return Held<BoardBindingsListView>(call, failed);
        }

        if (NotReceived<BoardBindingsListView>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        lock (_gate)
        {
            var found = _boards.FirstOrDefault(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal));
            if (found is null)
            {
                return Held<BoardBindingsListView>(call, new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board"));
            }

            var list = _boardBindings.TryGetValue(board, out var rows) ? [.. rows] : new List<BoardBindingRowView>();
            return Held<BoardBindingsListView>(call, new BoardBindingsListView(board, found.Board.AutoMove, list, BoardBindingCircles));
        }
    }

    public Task<Result<BoardBindingResult>> SaveBoardBinding(Uri api, string board, SaveBoardBindingBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var call = $"save-binding {board}|{body.Column}|{body.Event}|{body.Workflow}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardBindingResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardBindingResult>(call, refused);
        }

        lock (_gate)
        {
            return Held(call, UpsertFakeBinding(board, body));
        }
    }

    private Result<BoardBindingResult> UpsertFakeBinding(string board, SaveBoardBindingBody body)
    {
        var found = _boards.FirstOrDefault(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal));
        if (found is null)
        {
            return new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board");
        }

        if (string.Equals(body.Event, "enter", StringComparison.OrdinalIgnoreCase) && string.Equals(body.Column, body.OutcomeDestination, StringComparison.OrdinalIgnoreCase))
        {
            return new Error("SND-BOARD-008", ErrorKind.Invalid, "self-trigger loop refused");
        }

        if (!_boardBindings.TryGetValue(board, out var rows))
        {
            rows = [];
            _boardBindings[board] = rows;
        }

        var idx = FindBindingIndex(rows, body);
        var id = idx >= 0 ? rows[idx].Id : "bnd_" + (++_createdBindings).ToString("x16", CultureInfo.InvariantCulture);
        var nextRev = idx >= 0 ? rows[idx].Revision + 1 : 1;
        var row = new BoardBindingRowView(
            id, board, body.Column, body.Event.ToLowerInvariant(), body.ActionName, body.Filter, body.Workflow,
            WorkflowRevision: 1, SpecHash: "sha256:fake", found.Board.Repo, body.InputMap, body.OutcomeDestination,
            Paused: false, Disabled: false, Revision: nextRev, UpdatedAt: A.Noon);
        if (idx >= 0)
        {
            rows[idx] = row;
        }
        else
        {
            rows.Add(row);
        }

        return new BoardBindingResult(row, Sequence: nextRev);
    }

    private static int FindBindingIndex(List<BoardBindingRowView> rows, SaveBoardBindingBody body) =>
        rows.FindIndex(r =>
            (!string.IsNullOrWhiteSpace(body.Id) && string.Equals(r.Id, body.Id, StringComparison.Ordinal))
            || (string.Equals(r.Column, body.Column, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.Event, body.Event, StringComparison.OrdinalIgnoreCase)
                && string.Equals(r.Workflow, body.Workflow, StringComparison.OrdinalIgnoreCase)));

    public Task<Result<BoardBindingResult>> SetBoardBindingState(Uri api, string board, string binding, SetBoardBindingStateBody body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        var call = $"binding-state {board}|{binding}|{(body.Paused ? "paused" : "active")}|{(body.Disabled ? "disabled" : "enabled")}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardBindingResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardBindingResult>(call, refused);
        }

        lock (_gate)
        {
            if (!_boardBindings.TryGetValue(board, out var rows))
            {
                return Held<BoardBindingResult>(call, new Error("SND-BOARD-010", ErrorKind.NotFound, "no such binding"));
            }

            var idx = rows.FindIndex(r => string.Equals(r.Id, binding, StringComparison.Ordinal));
            if (idx < 0)
            {
                return Held<BoardBindingResult>(call, new Error("SND-BOARD-010", ErrorKind.NotFound, "no such binding"));
            }

            var updated = rows[idx] with { Paused = body.Paused, Disabled = body.Disabled, Revision = rows[idx].Revision + 1, UpdatedAt = A.Noon };
            rows[idx] = updated;
            return Held<BoardBindingResult>(call, new BoardBindingResult(updated, Sequence: updated.Revision));
        }
    }

    public Task<Result<BoardSettingsResult>> SetBoardSettings(Uri api, string board, bool autoMove, CancellationToken cancellationToken)
    {
        var call = $"board-settings {board}|{(autoMove ? "on" : "off")}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardSettingsResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardSettingsResult>(call, refused);
        }

        lock (_gate)
        {
            var idx = _boards.FindIndex(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal));
            if (idx < 0)
            {
                return Held<BoardSettingsResult>(call, new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board"));
            }

            var updated = _boards[idx].Board with { AutoMove = autoMove };
            _boards[idx] = _boards[idx] with { Board = updated };
            return Held<BoardSettingsResult>(call, new BoardSettingsResult(updated, Sequence: 1));
        }
    }

    public Task<Result<BoardSettingsResult>> SetBoardLayout(Uri api, string board, SetBoardLayoutBody body, CancellationToken cancellationToken)
    {
        var call = body switch
        {
            { Name: { } name } => $"board-name {board}|{name}",
            { SetIcon: true } => $"board-icon {board}|{body.Icon ?? ""}",
            _ => $"board-columns {board}|{string.Join(',', body.Columns ?? [])}",
        };
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<BoardSettingsResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<BoardSettingsResult>(call, refused);
        }

        lock (_gate)
        {
            var idx = _boards.FindIndex(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal));
            if (idx < 0)
            {
                return Held<BoardSettingsResult>(call, new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board"));
            }

            _boards[idx] = WithLayout(_boards[idx], board, body);
            return Held<BoardSettingsResult>(call, new BoardSettingsResult(_boards[idx].Board, Sequence: 1));
        }
    }

    // called under _gate
    private ComposedBoardView WithLayout(ComposedBoardView composed, string board, SetBoardLayoutBody body)
    {
        var row = composed.Board;
        row = row with { Name = body.Name ?? row.Name };
        if (body.SetIcon)
        {
            row = row with { Icon = string.IsNullOrWhiteSpace(body.Icon) ? null : body.Icon.Trim() };
        }

        if (body.Columns is not { Count: > 0 } columns)
        {
            return composed with { Board = row };
        }

        var renames = new Dictionary<string, string>(body.Renames ?? new Dictionary<string, string>(StringComparer.Ordinal), StringComparer.OrdinalIgnoreCase);
        RenameInBindings(board, renames);
        return composed with
        {
            Board = row with { Columns = [.. columns] },
            Cards = composed.Cards is { } cards ? [.. cards.Select(c => c with { Card = c.Card with { Column = Renamed(renames, c.Card.Column) } })] : null,
        };
    }

    private static string Renamed(Dictionary<string, string> renames, string column) => renames.GetValueOrDefault(column, column);

    // called under _gate
    private void RenameInBindings(string board, Dictionary<string, string> renames)
    {
        if (!_boardBindings.TryGetValue(board, out var rows))
        {
            return;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            rows[i] = rows[i] with { Column = Renamed(renames, rows[i].Column), OutcomeDestination = rows[i].OutcomeDestination is { } to ? Renamed(renames, to) : null };
        }
    }

    public Task<Result<ArchiveBoardResult>> ArchiveBoard(Uri api, string board, bool archived, CancellationToken cancellationToken)
    {
        var call = $"board-archive {board}|{(archived ? "archive" : "restore")}";
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (NotReceived<ArchiveBoardResult>(api) is { } unanswered)
        {
            return Held(call, unanswered);
        }

        if (BoardWriteError is { } refused)
        {
            return Held<ArchiveBoardResult>(call, refused);
        }

        lock (_gate)
        {
            var idx = _boards.FindIndex(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal));
            if (idx < 0)
            {
                return Held<ArchiveBoardResult>(call, new Error("SND-BOARD-404", ErrorKind.NotFound, "no such board"));
            }

            var row = _boards[idx].Board;
            if (archived)
            {
                _boards.RemoveAt(idx);
            }

            return Held<ArchiveBoardResult>(call, new ArchiveBoardResult(row, Sequence: 1));
        }
    }

    private async Task<Result<T>> Held<T>(string call, Result<T> answer)
    {
        Task? until;
        lock (_gate)
        {
            _ = _boardHolds.Remove(call, out until);
        }

        if (until is not null)
        {
            await until.ConfigureAwait(false);
        }

        return answer;
    }

    private Result<BoardsView> Boards(Uri api, string call, string? board)
    {
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (BoardsError is { } failed)
        {
            return failed;
        }

        if (NotReceived<BoardsView>(api) is { } unanswered)
        {
            return unanswered;
        }

        lock (_gate)
        {
            return new BoardsView([.. _boards.Select(static b => b.Board)], board is null ? null : _boards.FirstOrDefault(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal)));
        }
    }
}
