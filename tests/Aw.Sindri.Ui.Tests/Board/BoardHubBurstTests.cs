using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Reads that come close together are joined (issue 5742): a burst of events and the session beat don't each read and draw the board.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubBurstTests : IDisposable
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(BoardSamples.Noon);
    private readonly BoardHubViewModel _hub;

    public BoardHubBurstTests()
    {
        _hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: _clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private int Reads => _server.BoardCallLog.Count(static c => string.Equals(c, "get brd_1", StringComparison.Ordinal));

    private string Title => _hub.Columns.SelectMany(static c => c.Cards).Single().Title;

    public void Dispose() => _hub.Dispose();

    private void Serve(string title) => _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "Backlog", title, sessions: 1)], [], leftBehind: 0, BoardSamples.Github));

    private async Task Show()
    {
        Serve("First");
        await _hub.Connected(_url, Token);
        _hub.SetShown(shown: true);
        await _hub.CatchUp;
    }

    // moves the clock and waits until the board drew what the read it causes answers
    private async Task DrawnAfter(TimeSpan wait)
    {
        var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _hub.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.LeftBehindName), StringComparison.Ordinal))
            {
                _ = drawn.TrySetResult();
            }
        };
        _clock.Advance(wait);
        await drawn.Task.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token);   // real time: the fake clock never runs out on its own
    }

    [Fact]
    public async Task A_burst_of_events_reads_the_board_at_once_and_one_more_time()
    {
        await Show();
        var before = Reads;
        Serve("Second");
        await _hub.Connected(_url, Token);
        var atOnce = (Reads - before, Title);

        for (var i = 0; i < 10; i++)
        {
            await _hub.Connected(_url, Token);
        }

        Serve("Last");
        var during = Reads - before;
        await DrawnAfter(BoardHubViewModel.EventReadGap);

        Assert.Equal((1, "Second"), atOnce);
        Assert.Equal((1, 2, "Last"), (during, Reads - before, Title));
    }

    [Fact]
    public async Task An_event_after_a_quiet_second_reads_at_once()
    {
        await Show();
        await _hub.Connected(_url, Token);
        _clock.Advance(BoardHubViewModel.EventReadGap);
        Serve("Second");

        await _hub.Connected(_url, Token);

        Assert.Equal("Second", Title);
    }

    [Fact]
    public async Task A_read_that_waits_is_let_go_when_the_board_is_hidden()
    {
        await Show();
        await _hub.Connected(_url, Token);
        await _hub.Connected(_url, Token);
        var before = Reads;

        _hub.SetShown(shown: false);
        _clock.Advance(BoardHubViewModel.EventReadGap);

        Assert.Equal(before, Reads);
    }

    [Fact]
    public async Task The_session_beat_leaves_the_board_to_a_read_that_is_on_its_way()
    {
        await Show();
        _clock.Advance(BoardHubViewModel.SessionReadEvery - TimeSpan.FromSeconds(1));
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _server.HoldBoardCall("get brd_1", answer.Task);
        Serve("Event");
        var fromEvent = _hub.Connected(_url, Token);
        var before = Reads;

        _clock.Advance(TimeSpan.FromSeconds(1));
        var atBeat = Reads - before;
        answer.SetResult();
        await fromEvent;

        Assert.Equal((0, "Event"), (atBeat, Title));
    }
}
