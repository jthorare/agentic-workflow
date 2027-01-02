using System.Globalization;
using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>Nineteen boards on one computer: what a tap shows before Sindri answers, and how little is asked.</summary>
[Trait("Lane", "unit")]
public sealed class BoardSwitchFlowTests : IDisposable
{
    private const int Many = 19;
    private const string List = "GET /sindri/boards";
    private const string Move = "POST /sindri/board-cards/move";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;
    private BoardPicks _picks = BoardPicks.None;

    public BoardSwitchFlowTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _sindri.On(List, $$"""{"boards":[{{Rows()}}]}""");
        foreach (var n in Enumerable.Range(1, Many))
        {
            _sindri.On(Read(n), Board(n));
        }
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Fact]
    public async Task The_board_of_the_last_time_is_the_only_thing_asked_for()
    {
        _picks = BoardPicks.None.Opened("brd_7");

        var tab = Tab();
        await tab.Load();

        Assert.Equal([Read(7)], _sindri.Calls, StringComparer.Ordinal);
        Assert.Equal(("Board 7", "Card of 7"), (tab.BoardName, Assert.Single(tab.Cards).Title));
    }

    [Fact]
    public async Task A_remembered_board_that_is_gone_gives_way_to_the_first()
    {
        _picks = BoardPicks.None.Opened("brd_99");
        _sindri.On("GET /sindri/boards/brd_99", """{"title":"SND-BOARD-404","status":404,"detail":"No board brd_99"}""", HttpStatusCode.NotFound);

        var tab = Tab();
        await tab.Load();

        Assert.Equal(("Board 1", null), (tab.BoardName, tab.Problem));
        Assert.Equal("brd_1", _picks.Recent[0]);
    }

    [Fact]
    public async Task An_archived_board_still_answers_but_gives_way_to_the_first()
    {
        _picks = BoardPicks.None.Opened("brd_7");
        _sindri.On(Read(7), Board(7).Replace(Row(7) + "," + Row(8), Row(8), StringComparison.Ordinal));

        var tab = Tab();
        await tab.Load();

        Assert.Equal([Read(7), Read(1)], _sindri.Calls, StringComparer.Ordinal);
        Assert.Equal("Board 1", tab.BoardName);
    }

    [Fact]
    public async Task A_tapped_board_is_named_at_once_and_the_old_cards_go()
    {
        var tab = Tab();
        await tab.Load();
        var held = _sindri.Hold(Read(2));

        var picking = tab.Pick("brd_2");

        Assert.Equal(("Board 2", true, 0, null), (tab.BoardName, tab.IsLoading, tab.Cards.Count, tab.Empty));
        held.SetResult();
        await picking;
        Assert.Equal("Card of 2", Assert.Single(tab.Cards).Title);
    }

    [Fact]
    public async Task A_board_seen_before_shows_its_cards_before_Sindri_answers()
    {
        var tab = Tab();
        await tab.Load();
        await tab.Pick("brd_2");
        _sindri.Calls.Clear();
        var held = _sindri.Hold(Read(1));

        var picking = tab.Pick("brd_1");

        Assert.Equal(("Board 1", false, "Card of 1"), (tab.BoardName, tab.IsLoading, Assert.Single(tab.Cards).Title));
        held.SetResult();
        await picking;
        Assert.Equal([Read(1)], _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_board_shown_from_memory_says_from_when_it_is_when_the_read_fails()
    {
        var tab = Tab();
        await tab.Load();
        await tab.Pick("brd_2");
        _sindri.Drop(Read(1));

        await tab.Pick("brd_1");

        Assert.Equal("Card of 1", Assert.Single(tab.Cards).Title);
        Assert.NotNull(tab.Problem);
        Assert.NotNull(tab.Kept);
        Assert.False(tab.CanChange);
    }

    [Fact]
    public async Task Only_the_newest_boards_stay_in_memory()
    {
        var tab = Tab();
        await tab.Load();
        foreach (var n in Enumerable.Range(2, RecentBoards.Most))
        {
            await tab.Pick($"brd_{n.ToString(CultureInfo.InvariantCulture)}");
        }

        var held = _sindri.Hold(Read(1));
        var picking = tab.Pick("brd_1");

        Assert.True(tab.IsLoading);
        held.SetResult();
        await picking;
    }

    [Fact]
    public async Task Another_column_asks_for_nothing()
    {
        var tab = Tab();
        await tab.Load();
        _sindri.Calls.Clear();

        await tab.Columns[0].Open.Run();

        Assert.Empty(_sindri.Calls);
        Assert.Equal("To Do is empty", tab.Empty);
    }

    [Fact]
    public async Task A_moved_card_changes_its_column_before_Sindri_answers()
    {
        _sindri.On(Move, """{"card":{"id":"card_1","column":"To Do","title":"Card of 1","version":2}}""");
        var tab = Tab();
        await tab.Load();
        var held = _sindri.Hold(Move);

        var moving = tab.Cards[0].Moves[0].Open.Run();

        Assert.Empty(tab.Cards);
        Assert.Equal(["To Do 1", "In Progress 0"], tab.Columns.Select(static c => c.Label), StringComparer.Ordinal);

        // a read that was under way still has the card where it was
        await tab.Load();
        Assert.Empty(tab.Cards);

        _sindri.On(Read(1), Board(1).Replace("\"column\":\"In Progress\"", "\"column\":\"To Do\"", StringComparison.Ordinal));
        held.SetResult();
        await moving;
        Assert.Equal(["To Do 1", "In Progress 0"], tab.Columns.Select(static c => c.Label), StringComparer.Ordinal);
        Assert.Null(tab.Refused.Text);
    }

    [Fact]
    public async Task A_refused_move_puts_the_card_back_and_says_why()
    {
        _sindri.On(Move, """{"title":"SND-CARD-409","status":409,"detail":"This card changed."}""", HttpStatusCode.Conflict);
        var tab = Tab();
        await tab.Load();
        var held = _sindri.Hold(Move);
        var moving = tab.Cards[0].Moves[0].Open.Run();
        Assert.Empty(tab.Cards);

        // the board can't be read either: what shows is what was there before the tap
        _sindri.Drop(Read(1));
        held.SetResult();
        await moving;

        Assert.Equal("Card of 1", Assert.Single(tab.Cards).Title);
        Assert.Contains("This card changed.", tab.Refused.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_move_that_ends_after_the_person_left_the_board_leaves_the_other_board_alone()
    {
        _sindri.On(Move, """{"card":{"id":"card_1","column":"To Do","title":"Card of 1","version":2}}""");
        var tab = Tab();
        await tab.Load();
        var held = _sindri.Hold(Move);
        var moving = tab.Cards[0].Moves[0].Open.Run();
        await tab.Pick("brd_2");

        held.SetResult();
        await moving;

        Assert.Equal(("Board 2", "Card of 2"), (tab.BoardName, Assert.Single(tab.Cards).Title));
    }

    [Fact]
    public async Task The_picker_puts_favorites_first_then_the_recent_ones_and_finds_by_every_word()
    {
        var tab = Tab();
        await tab.Load();
        await tab.Pick("brd_5");
        var sheet = await Open(tab);

        Assert.Equal(["Board 5", "Board 1"], Names(sheet, "Recent"), StringComparer.Ordinal);
        Assert.Equal(Many - 2, Names(sheet, "All boards").Count);
        Assert.Equal("Board 5", Assert.Single(sheet.Groups.SelectMany(static g => g.Rows), static r => r.IsOn).Name);

        await Find(sheet, "Board 12").Star.Run();
        Assert.Equal(["Board 12"], Names(sheet, "Favorites"), StringComparer.Ordinal);
        Assert.Equal(["brd_12"], _picks.Favorites, StringComparer.Ordinal);

        sheet.Query = "12 board";
        Assert.Equal("Board 12", Assert.Single(sheet.Groups.SelectMany(static g => g.Rows)).Name);
        sheet.Query = "nothing like it";
        Assert.Equal("No board matches “nothing like it”", sheet.Empty);
    }

    [Fact]
    public async Task A_row_of_the_picker_closes_it_and_shows_the_board()
    {
        var tab = Tab();
        await tab.Load();
        var sheet = await Open(tab);

        await Find(sheet, "Board 9").Open.Run();

        Assert.Equal((null, "Board 9"), (tab.Sheet, tab.BoardName));
    }

    [Fact]
    public async Task The_picker_counts_what_waits_on_every_board()
    {
        const string Asks = """{"card":{"id":"card_w","column":"In Progress","title":"Asks","version":1},"status":{"word":"Needs you","tone":"waiting","line":"Asks","needsYou":true}}""";
        _sindri.On(Read(4), Board(4, "," + Asks));
        var tab = Tab();
        await tab.Load();

        var sheet = await Open(tab);

        Assert.Equal("1 needs you", Find(sheet, "Board 4").Waiting);
        Assert.Null(Find(sheet, "Board 3").Waiting);
        Assert.Equal(Many, _sindri.Calls.Count(static c => c.StartsWith("GET /sindri/boards/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_closed_picker_reads_no_further_board()
    {
        var tab = Tab();
        await tab.Load();
        var held = _sindri.Hold(Read(2));
        await tab.OpenBoards.Run();
        var counting = tab.SheetRead;

        tab.CloseSheet();
        held.SetResult();
        await counting;

        Assert.DoesNotContain(Read(3), _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task The_boards_can_be_picked_while_the_shown_one_cannot_be_read()
    {
        _picks = BoardPicks.None.Opened("brd_1");
        var tab = Tab();
        await tab.Load();
        _sindri.Drop(Read(2));
        await tab.Pick("brd_2");
        Assert.NotNull(tab.Problem);

        var sheet = await Open(tab);

        await Find(sheet, "Board 3").Open.Run();
        Assert.Equal(("Board 3", null), (tab.BoardName, tab.Problem));
    }

    private static async Task<BoardPickerSheet> Open(BoardsViewModel tab)
    {
        await tab.OpenBoards.Run();
        await tab.SheetRead;
        return Assert.IsType<BoardPickerSheet>(tab.Sheet);
    }

    private static BoardPickRow Find(BoardPickerSheet sheet, string name) =>
        sheet.Groups.SelectMany(static g => g.Rows).Single(r => string.Equals(r.Name, name, StringComparison.Ordinal));

    private static List<string> Names(BoardPickerSheet sheet, string group) =>
        [.. sheet.Groups.Single(g => string.Equals(g.Name, group, StringComparison.Ordinal)).Rows.Select(static r => r.Name)];

    private static string Read(int n) => string.Create(CultureInfo.InvariantCulture, $"GET /sindri/boards/brd_{n}");

    private static string Rows() => string.Join(',', Enumerable.Range(1, Many).Select(Row));

    private static string Row(int n) => string.Create(
        CultureInfo.InvariantCulture,
        $$"""{"id":"brd_{{n}}","name":"Board {{n}}","columns":["To Do","In Progress"],"autoMove":false}""");

    private static string Board(int n, string more = "") => string.Create(
        CultureInfo.InvariantCulture,
        $$$"""{"boards":[{{{Rows()}}}],"board":{"board":{{{Row(n)}}},"cards":[{"card":{"id":"card_{{{n}}}","column":"In Progress","title":"Card of {{{n}}}","version":1}}{{{more}}}],"prOnly":[],"leftBehind":0}}""");

    private BoardsViewModel Tab() => new(
        _api, static () => RemoteSindri.Address(5000), doors: null, _clock, snapshots: null, new KeptPicks(() => _picks, next => _picks = next));
}
