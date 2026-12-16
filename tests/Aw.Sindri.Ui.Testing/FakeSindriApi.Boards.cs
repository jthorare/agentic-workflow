using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The board calls of the fake: settable boards (each as its read composes it), a read or an Open in Rex that fails, each call recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<ComposedBoardView> _boards = [];
    private readonly List<string> _boardCalls = [];

    /// <summary>When set, ListBoards and GetBoard answer this error.</summary>
    public Error? BoardsError { get; set; }

    /// <summary>When set, FocusRex answers this refusal.</summary>
    public Error? FocusRexError { get; set; }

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

    public Task<Result<BoardsView>> ListBoards(Uri api, CancellationToken cancellationToken) => Boards(api, "list", board: null);

    public Task<Result<BoardsView>> GetBoard(Uri api, string board, CancellationToken cancellationToken) => Boards(api, "get " + board, board);

    public Task<Result<FocusRexResult>> FocusRex(Uri api, string block, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _boardCalls.Add("focus " + block);
        }

        if (NotReceived<FocusRexResult>(api) is { } unanswered)
        {
            return Task.FromResult(unanswered);
        }

        return Task.FromResult<Result<FocusRexResult>>(FocusRexError is { } refused ? refused : new FocusRexResult(block, "rex-session"));
    }

    private Task<Result<BoardsView>> Boards(Uri api, string call, string? board)
    {
        lock (_gate)
        {
            _boardCalls.Add(call);
        }

        if (BoardsError is { } failed)
        {
            return Task.FromResult<Result<BoardsView>>(failed);
        }

        if (NotReceived<BoardsView>(api) is { } unanswered)
        {
            return Task.FromResult(unanswered);
        }

        lock (_gate)
        {
            return Task.FromResult<Result<BoardsView>>(new BoardsView([.. _boards.Select(static b => b.Board)], board is null ? null : _boards.FirstOrDefault(b => string.Equals(b.Board.Id, board, StringComparison.Ordinal))));
        }
    }
}
