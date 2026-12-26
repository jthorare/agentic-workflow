using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Instructions;
using Xunit;

namespace Aw.Sindri.Testing;

/// <summary>Contract every <see cref="IStandingInstructions"/> honours: the general text and each board's are kept apart, and a text never written is empty.</summary>
public abstract class StandingInstructionsContract
{
    private static readonly BoardId _board = BoardId.From("brd-1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Creates a fresh store that holds no text.</summary>
    /// <returns>The store.</returns>
    protected abstract IStandingInstructions Create();

    /// <summary>A store nobody wrote to answers empty texts, not an error.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_text_never_written_is_empty()
    {
        var read = await Create().Read(_board, Token);

        Expect.True(read.IsSuccess);
        Expect.Equal(string.Empty, read.Value.All);
        Expect.Equal(string.Empty, read.Value.Board);
    }

    /// <summary>Each text comes back on its own side; another board's and the general read carry no board text.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Each_board_keeps_its_own_text()
    {
        var store = Create();
        _ = await store.Write(board: null, "general", Token);
        _ = await store.Write(_board, "of the board", Token);

        var own = (await store.Read(_board, Token)).Value;
        var other = (await store.Read(BoardId.From("brd-2"), Token)).Value;
        var alone = (await store.Read(board: null, Token)).Value;

        Expect.Equal("general", own.All);
        Expect.Equal("of the board", own.Board);
        Expect.Equal(string.Empty, other.Board);
        Expect.Equal(string.Empty, alone.Board);
    }

    /// <summary>An empty write takes the text away and leaves the other one.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task An_empty_write_takes_a_text_away()
    {
        var store = Create();
        _ = await store.Write(board: null, "general", Token);
        _ = await store.Write(_board, "of the board", Token);

        _ = await store.Write(_board, string.Empty, Token);
        var read = (await store.Read(_board, Token)).Value;

        Expect.Equal("general", read.All);
        Expect.Equal(string.Empty, read.Board);
    }
}
