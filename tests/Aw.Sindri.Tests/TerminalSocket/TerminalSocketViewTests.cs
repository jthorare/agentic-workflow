using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>A view whose client ended does not keep a live slot while the pane is slow (issue 6692).</summary>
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
        await NoneLive(sockets);

        var two = new FakeTerminalChannel(Hello);
        var second = View(FakeTerminalPaneSource.FromFixture(), two, sockets);
        await two.WaitForSent(1, Cancel);
        Assert.Null(two.Closed);
        Assert.False(running.IsCompleted);

        release.SetResult();
        two.End();
        await Task.WhenAll(running, second).WaitAsync(_within, TimeProvider.System, Cancel);
        Assert.Equal(["text:ls", "key:Enter"], source.Sent);
        Assert.Equal((0, 0), (sockets.Active, sockets.Finishing));
    }

    [Fact]
    public async Task A_revoke_after_the_clients_own_end_stops_the_typing_and_frees_the_view()
    {
        var sockets = new TerminalSocketLimiter(maxConcurrent: 1);
        var (source, _) = Slow();
        using var revoke = new CancellationTokenSource();
        var channel = new FakeTerminalChannel(Hello, Text("ls"), Enter) { Cut = revoke.Token };
        var running = View(source, channel, sockets);
        await source.TextWaiting.WaitAsync(Cancel);
        channel.End();
        await NoneLive(sockets);

        await revoke.CancelAsync();
        await running.WaitAsync(_within, TimeProvider.System, Cancel);

        Assert.Empty(source.Sent);
        Assert.Equal((0, 0), (sockets.Active, sockets.Finishing));
    }

    // why: the 1 s cut of the receive runs on the machine's clock, so this test waits past it
    [Fact]
    public async Task A_line_is_typed_when_Serve_reads_its_Enter_late_after_the_connection_went()
    {
        var (source, release) = Slow();
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var channel = new FakeTerminalChannel(Hello, Text("ls"), Enter) { Late = (2, read.Task) };
        var running = new TerminalSocketSession(source, static t => t == "good-token", _time.Provider)
            .Run(new(AgentId.From("claude-code"), SessionId.From("live")), channel, gone.Token).AsTask();
        await source.TextWaiting.WaitAsync(Cancel);

        await gone.CancelAsync();
        await Task.Delay(TimeSpan.FromSeconds(1.5), TimeProvider.System, Cancel);
        channel.End();
        read.SetResult();
        release.SetResult();
        await running.WaitAsync(_within, TimeProvider.System, Cancel);

        Assert.Equal(["text:ls", "key:Enter"], source.Sent);
    }

    [Fact]
    public async Task A_read_that_never_returns_ends_15_s_after_the_connection_went()
    {
        var (source, _) = Slow();
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        var channel = new FakeTerminalChannel(Hello, Text("ls"));
        var running = new TerminalSocketSession(source, static t => t == "good-token", _time.Provider)
            .Run(new(AgentId.From("claude-code"), SessionId.From("live")), channel, gone.Token).AsTask();
        await source.TextWaiting.WaitAsync(Cancel);

        await gone.CancelAsync();
        await _time.WaitForTimers(3, Cancel);   // hello, the ping and the typing's limit
        _time.Advance(TimeSpan.FromSeconds(14));
        Assert.False(channel.ReceiveCancelled);
        _time.Advance(TimeSpan.FromSeconds(1));
        await running.WaitAsync(_within, TimeProvider.System, Cancel);

        Assert.True(channel.ReceiveCancelled);
        Assert.Empty(source.Sent);
    }

    private static async Task NoneLive(TerminalSocketLimiter sockets)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Cancel);
        limit.CancelAfter(_within);   // a guard against a hang, not a race
        while (sockets.Active > 0)
        {
            await Task.Delay(5, limit.Token);
        }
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
}
