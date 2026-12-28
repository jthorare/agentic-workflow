using System.Globalization;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What an event announces reaches the screen, whatever reads are under way or fail.</summary>
[Trait("Lane", "unit")]
public sealed class ReadOnEventTests : IDisposable
{
    private const string Rows = "GET /sindri/needs-you";
    private const string Events = "GET /sindri/events";
    private const string Board = "GET /sindri/boards/brd_1";
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private Action<PhonePage>? _show;

    public ReadOnEventTests()
    {
        _http = new HttpClient(_sindri);
        _sindri.On(Rows, Waiting(1, question: false));
        _sindri.On("GET /sindri/decisions", """{"decisions":[],"empty":null,"asOf":{"cursor":1,"ledgerHead":1,"projectedAt":null,"rebuilding":false,"stalled":false}}""");
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On(Board, Cards("Old card"));
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public void A_question_that_arrives_while_an_older_read_is_under_way_is_shown() => UiPump.Run(async () =>
    {
        var (home, needsYou, _) = Home();
        var stream = Stream(8);
        await Start(home);
        var older = _sindri.Hold(Rows);
        needsYou.Reload.Execute(parameter: null);
        _sindri.On(Rows, Waiting(8, question: true));
        stream.SetResult();
        await Settle();
        older.SetResult();

        await Until(() => needsYou.Cards.Count == 1);
    });

    // #2953, the review: a computer that tags its list answers 304 while no row changed, and the reading after an event must still end.
    [Fact]
    public void An_event_that_changes_no_row_ends_the_reading() => UiPump.Run(async () =>
    {
        var (home, _, _) = Home();
        _sindri.Tags[Rows] = "\"same\"";
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        await Start(home);
        var before = Count(Rows);
        _sindri.On(Rows, Waiting(8, question: false));
        stream.SetResult();
        await Until(() => Count(Rows) > before);
        await Settle();
        var read = Count(Rows);

        for (var i = 0; i < 4; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
            await Settle();
        }

        Assert.Equal(read, Count(Rows));
    });

    [Fact]
    public void A_question_whose_read_fails_once_still_comes() => UiPump.Run(async () =>
    {
        var (home, needsYou, _) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        await Start(home);
        var before = Count(Rows);
        _sindri.Drop(Rows);
        stream.SetResult();
        await Until(() => Count(Rows) > before);
        await Settle();
        _sindri.On(Rows, Waiting(8, question: true));

        // why: the stream stays open, so only the read being made again can bring it
        for (var i = 0; i < 4 && needsYou.Cards.Count == 0; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Settle();
        }

        _ = Assert.Single(needsYou.Cards);
    });

    [Fact]
    public void The_history_is_not_streamed_from_its_start_when_the_first_read_fails() => UiPump.Run(async () =>
    {
        var (home, needsYou, _) = Home();
        _ = Stream(8);
        _sindri.Drop(Rows);
        home.Follow(LinkState.Connected(5000));
        await Until(() => Count(Rows) == 1);
        await Settle();
        Assert.Equal(0, Count(Events));

        _sindri.On(Rows, Waiting(8, question: true));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Until(() => Count(Events) == 1);
        _ = Assert.Single(needsYou.Cards);
    });

    [Fact]
    public void Ten_events_during_one_read_cost_one_more_read() => UiPump.Run(async () =>
    {
        var (home, needsYou, _) = Home();
        var stream = Stream(2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        await Start(home);
        var before = Count(Rows);
        var older = _sindri.Hold(Rows);
        needsYou.Reload.Execute(parameter: null);
        _sindri.On(Rows, Waiting(11, question: true));
        stream.SetResult();
        await Settle();
        older.SetResult();
        await Until(() => needsYou.Cards.Count == 1);
        await Settle();

        Assert.Equal(before + 2, Count(Rows));
    });

    [Fact]
    public void A_card_that_arrives_while_the_board_is_being_read_is_shown() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        home.Tab = "Boards";
        await Start(home);
        var older = _sindri.Hold(Board);
        boards.Reload.Execute(parameter: null);
        _sindri.On(Board, Cards("New card"));
        _sindri.On(Rows, Waiting(8, question: false));
        stream.SetResult();
        await Settle();
        older.SetResult();

        await Until(() => boards.Cards is [{ Title: "New card" }]);
    });

    [Fact]
    public void A_board_whose_read_fails_once_after_an_event_is_read_again() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        var before = Count(Board);
        _sindri.Drop(Board);
        _sindri.On(Rows, Waiting(8, question: false));
        stream.SetResult();
        await Until(() => Count(Board) > before);
        await Settle();
        _sindri.On(Board, Cards("New card"));

        // why: the stream stays open, so only the read being made again can bring it
        for (var i = 0; i < 4 && boards.Cards is not [{ Title: "New card" }]; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Settle();
        }

        Assert.Equal("New card", Assert.Single(boards.Cards).Title);
        Assert.Null(boards.Problem);
    });

    [Fact]
    public void A_board_that_keeps_failing_is_read_again_alone_and_holds_up_no_event() => UiPump.Run(async () =>
    {
        var (home, needsYou, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        _sindri.Drop(Board);
        home.Tab = "Boards";
        await Start(home);
        Assert.NotNull(boards.Problem);
        var (rows, board) = (Count(Rows), Count(Board));

        for (var i = 0; i < 10; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Settle();
        }

        Assert.Equal(rows, Count(Rows));
        Assert.InRange(Count(Board) - board, 3, 7);

        _sindri.On(Rows, Waiting(8, question: true));
        stream.SetResult();
        await Until(() => needsYou.Badge is not null);

        _sindri.On(Board, Cards("New card"));
        _clock.Advance(LiveReads.Again);
        await Until(() => boards.Cards is [{ Title: "New card" }]);
        Assert.Null(boards.Problem);
    });

    [Fact]
    public void A_tap_while_a_call_runs_still_does_nothing() => UiPump.Run(async () =>
    {
        var runs = 0;
        var gate = new TaskCompletionSource();
        var command = new PhoneCommand(() =>
        {
            runs++;
            return gate.Task;
        });

        var first = command.Run();
        await command.Run();
        gate.SetResult();
        await first;

        Assert.Equal(1, runs);
    });

    private static string Waiting(long cursor, bool question)
    {
        var at = cursor.ToString(CultureInfo.InvariantCulture);
        var row = question
            ? """{"id":"question:nightly@3:12:ask","kind":"question","label":"workflow","subject":null,"item":null,"title":"Ship it?","reason":"a run asks","repo":null,"urgency":"colour","since":"2026-01-01T00:00:00Z","recordedOnly":false,"notice":null,"answerKind":"text","primaryAction":null,"actions":[],"cli":"x"}"""
            : string.Empty;
        return $$$"""{"rows":[{{{row}}}],"empty":null,"asOf":{"cursor":{{{at}}},"ledgerHead":{{{at}}},"projectedAt":null,"rebuilding":false,"stalled":false}}""";
    }

    private static string Cards(string title) =>
        $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"{{{title}}}","version":1}}],"prOnly":[],"leftBehind":0}}""";

    // why: a chat or a terminal over the tabs hides the board, and an agent at work writes events all the time
    [Fact]
    public void A_tab_under_a_sheet_is_not_read_until_the_sheet_closes() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        _show!(new PhonePage("Terminal", new Covering(), static () => new object()));
        var (boardReads, rowReads) = (Count(Board), Count(Rows));
        _sindri.On(Rows, Waiting(8, question: false));
        _sindri.On(Board, Cards("New card"));
        stream.SetResult();
        await Until(() => Count(Rows) > rowReads);
        await Settle();
        Assert.Equal(boardReads, Count(Board));

        home.CloseSheet.Execute(parameter: null);
        await Until(() => boards.Cards is [{ Title: "New card" }]);
        Assert.Equal(boardReads + 1, Count(Board));
    });

    [Fact]
    public void A_sheet_that_covered_no_change_reads_nothing_when_it_closes() => UiPump.Run(async () =>
    {
        var (home, _, _) = Home();
        _ = Stream();
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        _show!(new PhonePage("Terminal", new Covering(), static () => new object()));
        var reads = Count(Board);

        home.CloseSheet.Execute(parameter: null);
        await Settle();

        Assert.Equal(reads, Count(Board));
    });

    private sealed class Covering : IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public void Shown(bool on)
        {
            // nothing to start or stop
        }
    }

    private TaskCompletionSource Stream(params long[] events)
    {
        _sindri.On(Events, string.Concat(events.Select(static e => $"data: {{\"sequence\":{e.ToString(CultureInfo.InvariantCulture)},\"type\":\"x\",\"occurredAt\":\"2026-01-01T00:00:00Z\"}}\n\n")));
        return _sindri.Hold(Events);
    }

    private (HomeViewModel Home, NeedsYouViewModel NeedsYou, BoardsViewModel Boards) Home()
    {
        var computer = ComputerId.Create("studio").Value;
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), computer, _clock);
        static Uri Address() => RemoteSindri.Address(5000);
        var needsYou = new NeedsYouViewModel(api, Address, new FakeAppLock(), _clock);
        var boards = new BoardsViewModel(api, Address);
        var home = new HomeViewModel(
            new Computer(computer, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            show =>
            {
                _show = show;
                return [new PhonePage("Needs You", needsYou, static () => new object()), new PhonePage("Boards", boards, static () => new object())];
            },
            readAll => new LiveReads(api, Address, _clock, readAll));
        return (home, needsYou, boards);
    }

    // Connected, with the first read done and the event stream asked for.
    private async Task Start(HomeViewModel home)
    {
        home.Follow(LinkState.Connected(5000));
        await Until(() => Count(Events) == 1);
        await Settle();
    }

    private int Count(string route) => _sindri.Calls.Count(c => string.Equals(c, route, StringComparison.Ordinal));

    private static Task Settle() => Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, TestContext.Current.CancellationToken);

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "it never showed");
            await Task.Delay(TimeSpan.FromMilliseconds(1), TimeProvider.System, TestContext.Current.CancellationToken);
        }
    }
}
