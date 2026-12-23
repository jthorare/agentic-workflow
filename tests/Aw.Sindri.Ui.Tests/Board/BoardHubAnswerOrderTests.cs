using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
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
    private readonly BoardHubViewModel _hub;

    public BoardHubAnswerOrderTests()
    {
        _server.SeedBoards(BoardSamples.Typical, _billing);
        _hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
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

    private IEnumerable<string> Titles() => _hub.Columns.SelectMany(static c => c.Cards).Select(static c => c.Title);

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
        await _hub.Connected(_url, Token);

        answer.SetResult();
        await older;

        Assert.Equal("Newer", Titles().Single());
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
