using System.Globalization;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>
/// What the whole app reads as it connects, as events come and as tabs are tapped: no tab waits for another, and nothing is read that can't
/// have changed.
/// </summary>
[Trait("Lane", "unit")]
public sealed class FreshTabsTests
{
    private const string Rows = Waits.Rows;
    private const string Events = "GET /sindri/events";
    private const string List = "GET /sindri/boards";
    private const string Board = "GET /sindri/boards/brd_1";
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    public FreshTabsTests()
    {
        _rig.Sindri.On(List, $$"""{"boards":[{{Row}}]}""");
        _rig.Sindri.On(Board, $$$"""
            {"boards":null,"board":{"board":{{{Row}}},
            "cards":[{"card":{"id":"card_1","column":"In Progress","title":"A card","version":1}}],"prOnly":[],"leftBehind":0}}
            """);
        _rig.Sindri.Tags[Rows] = "\"same\"";
        _ = _rig.Sindri.Open.Add(Events);
        _rig.Sindri.On(Events, string.Empty);
    }

    // The clock stands still from the connection until the cards are there, so the wait for Needs You adds none of its two seconds.
    [Fact]
    public void A_Needs_You_that_takes_two_seconds_does_not_hold_up_the_boards()
    {
        var slow = _rig.Sindri.Hold(Rows);
        _rig.Run(async () =>
        {
            var home = await Connect();
            var from = _rig.Clock.GetUtcNow();

            await _rig.Until(() => Boards(home).Cards.Count == 1);

            Assert.Equal(from, _rig.Clock.GetUtcNow());
            Assert.Null(home.Pages.Select(static p => p.Model).OfType<NeedsYouViewModel>().Single().Badge);
            _rig.Clock.Advance(TimeSpan.FromSeconds(2));
            slow.SetResult();
            await _rig.Until(() => Count(Events) == 1);
            Assert.Equal((1, 1, 1), (Count(Rows), Count(List), Count(Board)));
        });
    }

    // The stream belongs to the live reads and the boards to a tab. Only one client knows both the event and the list's tag.
    [Fact]
    public void The_tabs_and_the_live_reads_share_one_client()
    {
        var stream = Say("board.card.moved", 8);
        _rig.Run(async () =>
        {
            _ = await Connect();
            await _rig.Until(() => Count(Events) == 1);
            // why: a real answer takes a round trip, so the three calls are all out before the first one is back
            var (rows, list) = (_rig.Sindri.Hold(Rows), _rig.Sindri.Hold(List));
            stream.SetResult();
            await _rig.Until(() => Count(Board) == 2);
            rows.SetResult();
            list.SetResult();
            await Settle();

            Assert.Equal([$"{List} 8", $"{Board} 8", $"{Rows} 8"], _rig.Sindri.Waited.Order(StringComparer.Ordinal), StringComparer.Ordinal);
        });
    }

    // The list answers 304, which has no cursor of its own; the reading ends all the same, and the next event is heard.
    [Fact]
    public void An_unchanged_list_counts_as_read_up_to_the_event()
    {
        var stream = Say("board.card.moved", 8, 9);
        _rig.Run(async () =>
        {
            var home = await Connect();
            await _rig.Until(() => Count(Events) == 1);
            stream.SetResult();
            await _rig.Until(() => Count(Rows) == 2);
            await Settle();
            _rig.Clock.Advance(ReadPace.Apart);
            await _rig.Until(() => Count(Rows) == 3);
            await Minute();

            Assert.Equal((3, 3, 1), (Count(Rows), Count(Board), Count(Events)));
            Assert.Equal(9, home.Pages.Single(static p => p.Model is NeedsYouViewModel).Model.Head);
        });
    }

    [Theory]
    [InlineData("service.heartbeat")]
    [InlineData("context.map.refreshed")]
    [InlineData("codeindex.built")]
    [InlineData("home.row.changed")]
    public void A_hundred_events_about_something_else_read_nothing(string type)
    {
        var stream = Say(type, [.. Enumerable.Range(2, 100).Select(static i => (long)i)]);
        _rig.Run(async () =>
        {
            _ = await Connect();
            await _rig.Until(() => Count(Events) == 1);
            var before = _rig.Sindri.Calls.Count;
            stream.SetResult();

            await Minute();

            Assert.Equal(before, _rig.Sindri.Calls.Count);
        });
    }

    // A board that fails is read again alone, on its own pauses. Other events don't add to that.
    [Fact]
    public void Events_about_something_else_do_not_read_a_board_that_fails()
    {
        var stream = Say("service.heartbeat", [.. Enumerable.Range(2, 100).Select(static i => (long)i)]);
        _rig.Sindri.Drop(Board);
        _rig.Run(async () =>
        {
            _ = await Connect();
            await _rig.Until(() => Count(Events) == 1);
            await Settle();
            var (rows, board) = (Count(Rows), Count(Board));
            stream.SetResult();
            await Settle();

            Assert.Equal((rows, board), (Count(Rows), Count(Board)));
        });
    }

    [Fact]
    public void A_type_this_app_does_not_know_reads_the_page_again()
    {
        var stream = Say("something.new", 8);
        _rig.Run(async () =>
        {
            _ = await Connect();
            await _rig.Until(() => Count(Events) == 1);
            stream.SetResult();

            await _rig.Until(() => Count(Board) == 2);
        });
    }

    [Fact]
    public void Going_back_and_forth_between_tabs_reads_each_one_once_a_minute() => _rig.Run(async () =>
    {
        var home = await Connect();
        await _rig.Until(() => Count(Events) == 1);
        var before = (Count(Rows), Count(List));
        for (var i = 0; i < 5; i++)
        {
            (home.Tab, home.Tab) = ("Needs You", "Boards");
            await Settle();
        }

        Assert.Equal(before, (Count(Rows), Count(List)));

        _rig.Clock.Advance(ReadPace.GoodFor);
        home.Tab = "Needs You";
        await Settle();
        Assert.Equal((before.Item1 + 1, before.Item2), (Count(Rows), Count(List)));
    });

    // The boards are not read while another tab shows, so coming back to them must.
    [Fact]
    public void A_tab_that_an_event_changed_while_another_showed_is_read_as_it_comes_up()
    {
        var stream = Say("board.card.details.set", 8);
        _rig.Run(async () =>
        {
            var home = await Connect();
            await _rig.Until(() => Count(Events) == 1);
            home.Tab = "Needs You";
            stream.SetResult();
            await _rig.Until(() => Count(Rows) == 2);
            await Settle();
            Assert.Equal(1, Count(Board));

            home.Tab = "Boards";

            await _rig.Until(() => Count(Board) == 2);
        });
    }

    private static BoardsViewModel Boards(HomeViewModel home) => home.Pages.Select(static p => p.Model).OfType<BoardsViewModel>().Single();

    private async Task<HomeViewModel> Connect()
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive);
        return home;
    }

    private TaskCompletionSource Say(string type, params long[] events)
    {
        _rig.Sindri.On(Events, string.Concat(events.Select(e => string.Create(
            CultureInfo.InvariantCulture,
            $"data: {{\"sequence\":{e},\"type\":\"{type}\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}\n\n"))));
        return _rig.Sindri.Hold(Events);
    }

    private int Count(string route) => _rig.Sindri.Calls.Count(c => string.Equals(c, route, StringComparison.Ordinal));

    private async Task Minute()
    {
        for (var i = 0; i < 12; i++)
        {
            await Settle();
            _rig.Clock.Advance(TimeSpan.FromSeconds(5));
        }

        await Settle();
    }

    private static Task Settle() => Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
}
