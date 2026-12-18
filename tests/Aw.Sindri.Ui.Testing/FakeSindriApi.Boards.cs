using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The board calls of the fake: settable boards (each as its read composes it), a read or an Open in Rex that fails, each call recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<ComposedBoardView> _boards = [];
    private readonly List<string> _boardCalls = [];
    private readonly Dictionary<string, Task> _boardHolds = new(StringComparer.Ordinal);

    /// <summary>When set, ListBoards and GetBoard answer this error.</summary>
    public Error? BoardsError { get; set; }

    /// <summary>When set, FocusRex answers this refusal.</summary>
    public Error? FocusRexError { get; set; }

    /// <summary>When set, SyncRexWall answers this refusal.</summary>
    public Error? SyncWallError { get; set; }

    /// <summary>When set, SyncRexWall answers this result instead of the default one.</summary>
    public SyncRexWallResult? SyncWallResult { get; set; }

    /// <summary>Every board call, as 'list', 'get id' or 'focus block'.</summary>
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

    public Task<Result<BoardsView>> GetBoard(Uri api, string board, CancellationToken cancellationToken) => Held("get " + board, Boards(api, "get " + board, board));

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
