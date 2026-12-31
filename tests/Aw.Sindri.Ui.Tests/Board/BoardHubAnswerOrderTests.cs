using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Which of two reads in flight the board shows (issue 5997): an answer is not thrown away because an event asked for another one, and an answer from before a write, a pick or a newer answer is.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubAnswerOrderTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static readonly ComposedBoardView _billing =
        BoardSamples.Board([BoardSamples.Card("crd_9", "To Do", "Send the invoices")], [], leftBehind: 0, BoardSamples.Github) with { Board = new BoardRowView("brd_2", "Billing", ["To Do", "Done"], "acme/billing") };

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);
    private readonly BoardHubViewModel _hub;

    public BoardHubAnswerOrderTests()
    {
        _server.SeedBoards(BoardSamples.Typical, _billing);
        _hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _hub.Dispose();

    private async Task Show()
    {
        await _hub.Connected(_url, Token);
        _hub.SetShown(shown: true);
        await _hub.CatchUp;
    }

    private TaskCompletionSource Hold(string call)
    {
        var until = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall(call, until.Task);
        return until;
    }

    private static ComposedBoardView OneCard(string title) => BoardSamples.Board([BoardSamples.Card("crd_1", "Backlog", title)], [], leftBehind: 0, BoardSamples.Github);

    private static ComposedBoardView OneBusyCard(string title) => BoardSamples.Board([BoardSamples.Card("crd_1", "Backlog", title, sessions: 1)], [], leftBehind: 0, BoardSamples.Github);

    // lets the session beat read the board and waits until its answer is drawn
    private async Task Beat()
    {
        var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _hub.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.LeftBehindName), StringComparison.Ordinal))
            {
                _ = drawn.TrySetResult();
            }
        };
        _clock.Advance(BoardHubViewModel.SessionReadEvery);
        await drawn.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);   // real time: the fake clock never runs out on its own
    }

    private IEnumerable<string> Titles() => _hub.Columns.SelectMany(static c => c.Cards).Select(static c => c.Title);

    [Fact]
    public async Task A_delivered_reply_leaves_the_open_card_at_the_next_beat_also_with_no_session_on_the_board()
    {
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(1), [], new CardReplyStateView("ready", "terminal", "tok",
            Waiting: [new CardReplyWaitingView("id-1", "Waiting.", "book it", "owner")]));
        await Show();
        _hub.SelectCard(_hub.Columns.SelectMany(static c => c.Cards).First());
        await _hub.LoadReplies(Token);
        _ = Assert.Single(_hub.WaitingReplies);
        _server.CardReplies = new CardReplyDetailView(new CardReplyVersionView(1), [], new CardReplyStateView("ready", "terminal", "tok"));

        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _hub.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.WaitingReplies), StringComparison.Ordinal))
            {
                _ = read.TrySetResult();
            }
        };
        _clock.Advance(BoardHubViewModel.SessionReadEvery);
        await read.Task.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, Token);

        Assert.Empty(_hub.WaitingReplies);
    }

    [Fact]
    public async Task An_event_does_not_throw_away_the_picked_boards_answer()
    {
        await Show();
        var board = Hold("get brd_2");
        var pick = _hub.Pick("brd_2", Token);
        var list = Hold("list");
        var refresh = _hub.Connected(_url, Token);

        board.SetResult();
        await pick;
        var shown = (_hub.BoardName, _hub.IsReading, _hub.VisibleCards);
        list.SetResult();
        await refresh;

        Assert.Equal(("Billing", false, 1), shown);
        Assert.Equal("Billing", _hub.BoardName);
    }

    [Fact]
    public async Task An_event_does_not_throw_away_the_workflow_list()
    {
        _server.WorkflowsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _hub.Connected(_url, Token);
        _hub.SetShown(shown: true);
        var list = Hold("list");
        var refresh = _hub.Connected(_url, Token);

        _server.WorkflowsGate.SetResult();
        await _hub.CatchUp;
        var read = _hub.AvailableWorkflowSlugs.Count;
        list.SetResult();
        await refresh;

        Assert.NotEqual(0, read);
    }

    [Fact]
    public async Task A_late_answer_for_the_board_left_never_shows()
    {
        await Show();
        var late = Hold("get brd_2");
        var left = _hub.Pick("brd_2", Token);
        await _hub.Pick("brd_1", Token);

        late.SetResult();
        await left;

        Assert.Equal("Engineering", _hub.BoardName);
    }

    [Fact]
    public async Task An_answer_asked_for_before_a_write_never_shows_after_it()
    {
        _server.SeedBoards(OneCard("Before"));
        await Show();
        _server.SeedBoards(OneCard("Between"));
        var older = Hold("get brd_1");
        var fromEvent = _hub.Connected(_url, Token);
        _server.SeedBoards(OneCard("After"));
        var list = Hold("list");
        var afterWrite = _hub.Refresh(_url, Token);

        older.SetResult();
        await fromEvent;
        var meanwhile = Titles().Single();
        list.SetResult();
        await afterWrite;

        Assert.Equal(("Before", "After"), (meanwhile, Titles().Single()));
    }

    [Fact]
    public async Task An_older_answer_never_replaces_a_newer_one_when_both_came_from_events()
    {
        _server.SeedBoards(OneCard("Older"));
        await Show();
        var answer = Hold("get brd_1");
        var older = _hub.Connected(_url, Token);
        _server.SeedBoards(OneCard("Newer"));
        _clock.Advance(BoardHubViewModel.EventReadGap);   // sooner, the second event's read would wait
        await _hub.Connected(_url, Token);

        answer.SetResult();
        await older;

        Assert.Equal("Newer", Titles().Single());
    }

    [Fact]
    public async Task An_event_answer_asked_for_before_the_session_beat_never_replaces_the_beats()
    {
        _server.SeedBoards(OneBusyCard("First"));
        await Show();
        _server.SeedBoards(OneBusyCard("Event"));
        var answer = Hold("get brd_1");
        var fromEvent = _hub.Connected(_url, Token);
        _server.SeedBoards(OneBusyCard("Beat"));
        await Beat();

        answer.SetResult();
        await fromEvent;

        Assert.Equal("Beat", Titles().Single());
    }

    [Fact]
    public async Task An_event_still_listing_the_boards_during_a_beat_shows_its_newer_answer()
    {
        _server.SeedBoards(OneBusyCard("First"));
        await Show();
        var list = Hold("list");
        var fromEvent = _hub.Connected(_url, Token);
        _server.SeedBoards(OneBusyCard("Beat"));
        await Beat();

        _server.SeedBoards(OneBusyCard("Event"));
        list.SetResult();
        await fromEvent;

        Assert.Equal("Event", Titles().Single());
    }

    [Fact]
    public async Task An_answer_that_lands_after_the_board_was_hidden_is_dropped()
    {
        _server.SeedBoards(OneCard("Shown"));
        await Show();
        _server.SeedBoards(OneCard("Late"));
        var answer = Hold("get brd_1");
        var reading = _hub.Connected(_url, Token);
        _hub.SetShown(shown: false);

        answer.SetResult();
        await reading;

        Assert.Equal("Shown", Titles().Single());
    }
}
