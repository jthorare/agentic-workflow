using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.TerminalSocket;

/// <summary>What waits to be typed while the pane is slow is bounded, and the client is still read (issue 6669).</summary>
[Lane(TestLane.Unit)]
public sealed class TerminalSocketQueueTests
{
    private const string Hello = """{"t":"hello","v":1,"token":"good-token","cols":120,"rows":36}""";
    private const string Text = """{"t":"key","text":"ls"}""";
    private const string Enter = """{"t":"key","key":"Enter"}""";
    private static readonly TimeSpan _within = TimeSpan.FromSeconds(10);
    private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly FakeTime _time = new();
    private readonly TerminalSocketLimiter _sockets = new();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private FakeTerminalPaneSource Slow()
    {
        var source = FakeTerminalPaneSource.FromFixture();
        source.TextHeld = _held.Task;
        return source;
    }

    private Task View(FakeTerminalPaneSource source, FakeTerminalChannel channel) =>
        new TerminalSocketSession(source, static t => t == "good-token", _time.Provider, _sockets)
            .Run(new(AgentId.From("claude-code"), SessionId.From("live")), channel, Cancel).AsTask();

    [Theory]
    [InlineData(2_000, 1)]
    [InlineData(20, 500_000)]
    public async Task Too_much_waiting_closes_4017_and_types_none_of_it(int messages, int size)
    {
        var source = Slow();
        var channel = new FakeTerminalChannel(Hello, Text);
        var run = View(source, channel);
        await source.TextWaiting.WaitAsync(Cancel);

        for (var i = 0; i < messages; i++)
        {
            await channel.Feed($$"""{"t":"paste","text":"{{new string('x', size)}}"}""");
        }

        await run.WaitAsync(_within, TimeProvider.System, Cancel);

        Assert.Equal(4017, channel.Closed?.Code);
        Assert.Empty(source.Sent);
    }

    [Fact]
    public async Task A_pong_is_read_while_many_messages_wait()
    {
        var source = Slow();
        var channel = new FakeTerminalChannel(Hello, Text);
        var run = View(source, channel);
        await source.TextWaiting.WaitAsync(Cancel);
        for (var i = 0; i < 600; i++)
        {
            await channel.Feed(Enter);
        }

        await _time.WaitForTimers(2, Cancel);   // hello and the ping
        _time.Advance(TimeSpan.FromSeconds(15));
        await _time.WaitForTimers(3, Cancel);   // the pong deadline
        await channel.Feed("""{"t":"pong"}""");
        await _time.WaitForTimers(4, Cancel);   // the next ping: the pong arrived

        Assert.Null(channel.Closed);
        channel.End();
        _held.SetResult();
        await run.WaitAsync(_within, TimeProvider.System, Cancel);
    }

    [Fact]
    public async Task A_view_that_waits_too_long_for_its_turn_closes_4017_and_types_nothing()
    {
        var first = Slow();
        var one = new FakeTerminalChannel(Hello, Text);
        var running = View(first, one);
        await first.TextWaiting.WaitAsync(Cancel);
        var second = FakeTerminalPaneSource.FromFixture();
        var two = new FakeTerminalChannel(Hello, Text, Enter);

        var waiting = View(second, two);
        for (var i = 0; i < 100 && !waiting.IsCompleted; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            _ = await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, Cancel));
        }

        await waiting.WaitAsync(_within, TimeProvider.System, Cancel);
        Assert.Equal(4017, two.Closed?.Code);
        Assert.Empty(second.Sent);
        one.End();
        _held.SetResult();
        await running.WaitAsync(_within, TimeProvider.System, Cancel);
    }
}
