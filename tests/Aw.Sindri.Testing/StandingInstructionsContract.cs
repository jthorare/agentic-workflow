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
        _ = await store.Write(board: null, "general", baseVersion: null, Token);
        _ = await store.Write(_board, "of the board", baseVersion: null, Token);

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
        _ = await store.Write(board: null, "general", baseVersion: null, Token);
        _ = await store.Write(_board, "of the board", baseVersion: null, Token);

        _ = await store.Write(_board, string.Empty, baseVersion: null, Token);
        var read = (await store.Read(_board, Token)).Value;

        Expect.Equal("general", read.All);
        Expect.Equal(string.Empty, read.Board);
    }

    /// <summary>A write made from the text as it stands is taken.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_write_from_the_current_version_is_taken()
    {
        var store = Create();
        _ = await store.Write(board: null, "one", baseVersion: null, Token);

        var written = await store.Write(board: null, "two", StandingTexts.VersionOf("one"), Token);

        Expect.True(written.IsSuccess);
        Expect.Equal("two", (await store.Read(board: null, Token)).Value.All);
    }

    /// <summary>A write made from an older text stores nothing and says what stands now.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_stale_version_writes_nothing_and_names_the_current_text()
    {
        var store = Create();
        _ = await store.Write(_board, "now", baseVersion: null, Token);

        var written = await store.Write(_board, "mine", StandingTexts.VersionOf("before"), Token);

        Expect.Equal("SND-STANDING-001", written.Error.Code);
        var members = written.Error.Extensions!.ToDictionary(static m => m.Key, static m => m.Value.GetString(), StringComparer.Ordinal);
        Expect.Equal("now", members["currentText"]);
        Expect.Equal(StandingTexts.VersionOf("now"), members["currentVersion"]);
        Expect.Equal("now", (await store.Read(_board, Token)).Value.Board);
    }

    /// <summary>Of two writes made from one version at the same time, one is refused.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task Two_writes_from_one_version_give_one_refusal()
    {
        var store = Create();
        var from = StandingTexts.VersionOf(string.Empty);

        var both = await Task.WhenAll(
            Task.Run(async () => await store.Write(board: null, "first", from, Token), Token),
            Task.Run(async () => await store.Write(board: null, "second", from, Token), Token));

        Expect.Equal(1, both.Count(static w => w.IsError));
    }

    /// <summary>A write that names no version replaces whatever is there.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_write_without_a_version_replaces_as_before()
    {
        var store = Create();
        _ = await store.Write(board: null, "one", baseVersion: null, Token);

        var written = await store.Write(board: null, "two", baseVersion: null, Token);

        Expect.True(written.IsSuccess);
        Expect.Equal("two", (await store.Read(board: null, Token)).Value.All);
    }

    /// <summary>A removed text is versioned as an empty one, so a write made from before the removal is refused.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task A_removed_text_has_the_version_of_an_empty_one()
    {
        var store = Create();
        _ = await store.Write(board: null, "one", baseVersion: null, Token);
        _ = await store.Write(board: null, string.Empty, baseVersion: null, Token);

        var stale = await store.Write(board: null, "two", StandingTexts.VersionOf("one"), Token);
        var taken = await store.Write(board: null, "two", StandingTexts.VersionOf(string.Empty), Token);

        Expect.True(stale.IsError);
        Expect.True(taken.IsSuccess);
    }
}
