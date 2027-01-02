using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Snapshots;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Snapshots;

/// <summary>What the phone keeps on its disk of a computer: how it is protected, and that a wipe leaves nothing.</summary>
[Trait("Lane", "integration")]
public sealed class SnapshotCacheTests : IDisposable
{
    private const string Studio = "studio";
    private const string Work = "work";
    private static readonly DateTimeOffset _at = KnownInstants.Epoch;

    private readonly TempFolder _temp = new();
    private readonly FakeProtectedFiles _files;
    private readonly SnapshotCache _cache;

    public SnapshotCacheTests()
    {
        _files = new FakeProtectedFiles(Path.Combine(_temp.Path, "snapshots"));
        _cache = new SnapshotCache(_files);
    }

    public void Dispose() => _temp.Dispose();

    [Fact]
    public async Task What_was_kept_is_there_after_the_app_starts_again()
    {
        await _cache.Keep(Studio, Boards("A card"), _cache.Turn);

        var again = new SnapshotCache(_files);

        Assert.True(again.Has<BoardsSnapshot>(Studio));
        var read = again.Read<BoardsSnapshot>(Studio);
        Assert.Equal(_at, read?.At);
        Assert.Equal("A card", read?.Board.Cards?[0].Card.Title);
    }

    [Fact]
    public async Task Every_file_is_written_encrypted_and_kept_out_of_backups()
    {
        await KeepAll(Studio);
        await _cache.Keep(Studio, Boards("Changed", minutes: 1), _cache.Turn);

        Assert.Equal(3, _files.Files.Length);
        Assert.All(_files.Files, f => Assert.Contains(f, _files.Encrypted, StringComparer.Ordinal));
        Assert.All(_files.Files, f => Assert.Contains(f, _files.OutOfBackups));
        Assert.Contains(_files.Folder, _files.OutOfBackups);
    }

    [Fact]
    public async Task No_file_s_name_says_which_computer_it_is_of()
    {
        await KeepAll(Studio);

        Assert.DoesNotContain(_files.Files, static f => Path.GetFileName(f).Contains(Studio, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_notes_of_a_card_stay_off_the_disk()
    {
        var board = Boards("A card").Board;
        var noted = board with { Cards = [new BoardCardView(new BoardCardRowView("card_1", "Todo", "A card", Notes: "private words"))] };

        await _cache.Keep(Studio, BoardsSnapshot.Of(_at, [board.Board], noted), _cache.Turn);

        Assert.DoesNotContain("private words", await File.ReadAllTextAsync(Assert.Single(_files.Files), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wipe_of_one_computer_leaves_the_other_one_s()
    {
        await KeepAll(Studio);
        await KeepAll(Work);

        _cache.Wipe(Studio);

        Assert.Equal(3, _files.Files.Length);
        Assert.Null(_cache.Read<NeedsYouSnapshot>(Studio));
        Assert.NotNull(_cache.Read<NeedsYouSnapshot>(Work));
    }

    [Fact]
    public async Task A_wipe_of_everything_leaves_no_file()
    {
        await KeepAll(Studio);
        await KeepAll(Work);

        _cache.WipeAll();

        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task A_read_that_began_before_the_wipe_brings_nothing_back()
    {
        var turn = _cache.Turn;
        _cache.Wipe(Studio);

        await _cache.Keep(Studio, Boards("A card"), turn);
        await _cache.Flush();

        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task A_write_under_way_ends_before_the_wipe_does()
    {
        using var writing = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        _files.Writing = () =>
        {
            writing.Set();
            go.Wait(TestContext.Current.CancellationToken);
        };
        var kept = _cache.Keep(Studio, Boards("A card"), _cache.Turn);
        writing.Wait(TestContext.Current.CancellationToken);

        var wiped = Task.Run(() => _cache.Wipe(Studio), TestContext.Current.CancellationToken);
        go.Set();
        await Task.WhenAll(kept, wiped);

        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task A_busy_board_is_written_at_most_twice_a_minute_and_the_last_one_as_the_app_leaves()
    {
        for (var i = 0; i < 20; i++)
        {
            await _cache.Keep(Studio, Boards("Card " + i.ToString(CultureInfo.InvariantCulture), seconds: i), _cache.Turn);
        }

        _ = Assert.Single(_files.Encrypted);

        await _cache.Flush();

        Assert.Equal(2, _files.Encrypted.Count);
        Assert.Equal("Card 19", new SnapshotCache(_files).Read<BoardsSnapshot>(Studio)?.Board.Cards?[0].Card.Title);
    }

    [Fact]
    public async Task What_waits_to_be_written_goes_with_a_wipe()
    {
        await _cache.Keep(Studio, Boards("First"), _cache.Turn);
        await _cache.Keep(Studio, Boards("Second", seconds: 1), _cache.Turn);

        _cache.WipeAll();
        await _cache.Flush();

        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task A_phone_that_is_locked_keeps_nothing_and_nothing_fails()
    {
        _files.IsLocked = true;

        await _cache.Keep(Studio, Boards("A card"), _cache.Turn);

        Assert.Null(_cache.Read<BoardsSnapshot>(Studio));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"at":"2026-01-01T00:00:00Z"}""")]
    public async Task A_file_that_does_not_read_counts_as_none(string content)
    {
        await _cache.Keep(Studio, Boards("A card"), _cache.Turn);
        await File.WriteAllTextAsync(Assert.Single(_files.Files), content, TestContext.Current.CancellationToken);

        Assert.Null(_cache.Read<BoardsSnapshot>(Studio));
    }

    [Fact]
    public async Task A_board_too_big_to_draw_at_once_is_not_kept()
    {
        await _cache.Keep(Studio, Boards("A card"), _cache.Turn);

        await _cache.Keep(Studio, Boards(new string('x', SnapshotCache.MaxBytes), minutes: 1), _cache.Turn);

        Assert.Empty(_files.Files);
    }

    [Fact]
    public async Task What_is_left_of_a_computer_that_is_not_saved_any_more_goes()
    {
        await KeepAll(Studio);
        await KeepAll(Work);

        _cache.KeepOnly([Work]);

        Assert.False(_cache.Has<BoardsSnapshot>(Studio));
        Assert.True(_cache.Has<BoardsSnapshot>(Work));
    }

    [Fact]
    public async Task A_wipe_says_whose_snapshots_went()
    {
        var told = new List<string?>();
        _cache.Wiped = told.Add;
        await KeepAll(Studio);

        _cache.Wipe(Studio);
        _cache.WipeAll();

        Assert.Equal([Studio, null], told);
    }

    [Fact]
    public async Task A_phone_without_protected_files_keeps_nothing()
    {
        var none = new SnapshotCache(files: null);

        await none.Keep(Studio, Boards("A card"), none.Turn);
        none.WipeAll();

        Assert.False(none.Has<BoardsSnapshot>(Studio));
        Assert.Null(none.Read<BoardsSnapshot>(Studio));
    }

    private async Task KeepAll(string computer)
    {
        await _cache.Keep(computer, Boards("A card"), _cache.Turn);
        await _cache.Keep(computer, new NeedsYouSnapshot(_at, [new KeptRow("decision:DEC-1", "Title", "Reason", "Question?")]), _cache.Turn);
        await _cache.Keep(computer, new UsageSnapshot(_at, new UsageLimitsView([])), _cache.Turn);
    }

    private static BoardsSnapshot Boards(string card, int minutes = 0, int seconds = 0)
    {
        var row = new BoardRowView("brd_1", "Sprint", ["Todo"]);
        return BoardsSnapshot.Of(
            _at.AddMinutes(minutes).AddSeconds(seconds),
            [row],
            new ComposedBoardView(row, [new BoardCardView(new BoardCardRowView("card_1", "Todo", card))], [], LeftBehind: 0));
    }
}
