using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>What one view does not keep from the others while the pane is slow: a live slot after its client ended, and the turn to type (issue 6692).</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalSocketViewTests
{
    private const string Hello = """{"t":"hello","v":1,"token":"good-token","cols":120,"rows":36}""";
    private const string Enter = """{"t":"key","key":"Enter"}""";
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(10);
    private readonly FakeTime _time = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private static string Text(string text) => $$"""{"t":"key","text":"{{text}}"}""";

    private static (FakeTerminalPaneSource Source, TaskCompletionSource Release) Slow()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = FakeTerminalPaneSource.FromFixture();
        source.TextHeld = release.Task;
        return (source, release);
    }

    private Task View(FakeTerminalPaneSource source, FakeTerminalChannel channel, TerminalSocketLimiter sockets) =>
        new TerminalSocketSession(source, static t => t == "good-token", _time.Provider, sockets)
            .Run(new(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();

    [Fact]
    public async Task A_view_whose_client_ended_frees_its_slot_while_its_line_is_still_typed()
    {
        var sockets = new TerminalSocketLimiter(maxConcurrent: 1);
        var (source, release) = Slow();
        var one = new FakeTerminalChannel(Hello, Text("ls"), Enter);
        var running = View(source, one, sockets);
        await source.TextWaiting.WaitAsync(Cancel);

        one.End();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        limit.CancelAfter(_within);   // a guard against a hang, not a race
        while (sockets.Active > 0)
        {
            await Task.Delay(5, limit.Token);
        }

        var two = new FakeTerminalChannel(Hello);
        var second = View(FakeTerminalPaneSource.FromFixture(), two, sockets);
        await two.WaitForSent(1, Cancel);
        Assert.Null(two.Closed);
        Assert.False(running.IsCompleted);

        release.SetResult();
        two.End();
        await Task.WhenAll(running, second).WaitAsync(_within, TimeProvider.System, Cancel);
        Assert.Equal(["text:ls", "key:Enter"], source.Sent);
    }

    [Fact]
    public void Finishing_views_are_bounded_too()
    {
        var sockets = new TerminalSocketLimiter(maxConcurrent: 1);
        using var first = sockets.TryAcquire();
        first!.Finish();
        using var second = sockets.TryAcquire();
        second!.Finish();   // one is finishing already: this one keeps its slot

        Assert.Null(sockets.TryAcquire());
        Assert.Equal((1, 1), (sockets.Active, sockets.Finishing));
        first.Dispose();
        second.Dispose();
        Assert.Equal((0, 0), (sockets.Active, sockets.Finishing));
    }

    [Fact]
    public async Task Another_view_of_the_session_types_its_line_after_the_line_being_typed()
    {
        var sockets = new TerminalSocketLimiter();
        var (source, release) = Slow();
        var one = new FakeTerminalChannel(Hello, Text("a1"), Enter, Text("a2"), Enter);
        var first = View(source, one, sockets);
        await source.TextWaiting.WaitAsync(Cancel);
        var two = new FakeTerminalChannel(Hello, Text("b1"), Enter);
        var second = View(source, two, sockets);
        await _time.WaitForTimers(5, Cancel);   // hello and ping of each view, and the wait of the second for its turn

        one.End();
        two.End();
        release.SetResult();
        await Task.WhenAll(first, second).WaitAsync(_within, TimeProvider.System, Cancel);

        Assert.Equal(["text:a1", "key:Enter", "text:b1", "key:Enter", "text:a2", "key:Enter"], source.Sent);
    }

    [Fact]
    public async Task A_view_that_gave_its_turn_away_still_types_the_rest_however_long_the_other_line_takes()
    {
        var sockets = new TerminalSocketLimiter();
        var (mine, releaseMine) = Slow();
        var (other, releaseOther) = Slow();
        var one = new FakeTerminalChannel(Hello, Text("a1"), Enter, Text("a2"), Enter);
        var first = View(mine, one, sockets);
        await mine.TextWaiting.WaitAsync(Cancel);
        var two = new FakeTerminalChannel(Hello, Text("b1"), Enter);
        var second = View(other, two, sockets);
        await _time.WaitForTimers(5, Cancel);

        releaseMine.SetResult();
        await other.TextWaiting.WaitAsync(_within, TimeProvider.System, Cancel);
        _time.Advance(TimeSpan.FromSeconds(6));
        releaseOther.SetResult();
        one.End();
        two.End();
        await Task.WhenAll(first, second).WaitAsync(_within, TimeProvider.System, Cancel);

        Assert.Null(one.Closed);
        Assert.Equal(["text:a1", "key:Enter", "text:a2", "key:Enter"], mine.Sent);
    }
}
