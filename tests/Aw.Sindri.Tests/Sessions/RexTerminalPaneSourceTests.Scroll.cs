using System.Globalization;
using System.Threading.Channels;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>Scrolling a Rex pane, and how soon a typed key shows when only the `rex` CLI answers (issue 5742).</summary>
public sealed partial class RexTerminalPaneSourceTests
{
    [Fact]
    public async Task Scroll_shows_the_history_and_typing_comes_back_to_the_live_screen()
    {
        Screen(Lines(1, 50));
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 10), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        var live = await Until(frames, static f => f.Back == 0);
        Assert.Equal((40, "line 41", "line 50"), (live.Hist, live.Rows[0], live.Rows[^1]));

        Assert.True((await pane.Scroll(5, Token)).IsSuccess);
        var back = await Until(frames, static f => f.Back == 5);
        Assert.Equal((40, 10, "line 36", "line 45"), (back.Hist, back.Rows.Count, back.Rows[0], back.Rows[^1]));

        Assert.True((await pane.Scroll(999, Token)).IsSuccess);
        Assert.Equal("line 1", (await Until(frames, static f => f.Back == 40)).Rows[0]);

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        Assert.Equal("line 50", (await Until(frames, static f => f.Back == 0)).Rows[^1]);
    }

    [Fact]
    public async Task The_wheel_moves_the_view_through_the_history_and_stops_at_the_live_screen()
    {
        Screen(Lines(1, 50));
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 10), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        _ = await Until(frames, static f => f.Back == 0);

        Assert.True((await pane.Wheel(3, 1, 1, Token)).IsSuccess);
        Assert.Equal("line 38", (await Until(frames, static f => f.Back == 3)).Rows[0]);
        Assert.True((await pane.Wheel(-2, 1, 1, Token)).IsSuccess);
        Assert.Equal("line 40", (await Until(frames, static f => f.Back == 1)).Rows[0]);
        Assert.True((await pane.Wheel(-9, 1, 1, Token)).IsSuccess);
        Assert.Equal("line 41", (await Until(frames, static f => f.Back == 0)).Rows[0]);
    }

    [Fact]
    public async Task New_output_leaves_a_scrolled_view_on_the_same_lines()
    {
        Screen(Lines(1, 50));
        await using var pane = (await Rex().Open(Ref(), new HostSize(100, 10), Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        _ = await Until(frames, static f => f.Back == 0);
        Assert.True((await pane.Scroll(5, Token)).IsSuccess);
        _ = await Until(frames, static f => f.Back == 5);

        Screen(Lines(1, 54));

        var grown = await Until(frames, static f => f.Hist == 44);
        Assert.Equal((9, "line 36", "line 45"), (grown.Back, grown.Rows[0], grown.Rows[^1]));
    }

    [Fact]
    public async Task An_echo_drawn_after_the_first_capture_shows_15_ms_later_and_not_at_the_next_tick()
    {
        var clock = new ArmedClock();
        await using var pane = (await Rex(clock).Open(Ref(), size: null, Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        await clock.Armed(350, limit.Token);
        var typed = clock.GetTimestamp();

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await clock.Armed(15, limit.Token);   // the capture right after the key saw no echo
        Screen("claude> echoed\n");
        clock.Advance(TimeSpan.FromMilliseconds(15));

        Assert.True(await next);
        Assert.Equal(["claude> echoed"], frames.Current.Rows);
        Assert.Equal(TimeSpan.FromMilliseconds(15), clock.GetElapsedTime(typed));
    }

    [Fact]
    public async Task A_key_is_looked_for_after_15_35_70_and_140_ms_and_a_new_key_starts_the_looks_over()
    {
        var clock = new ArmedClock();
        await using var pane = (await Rex(clock).Open(Ref(), size: null, Token)).Value;
        using var limit = Limit();
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        await clock.Armed(350, limit.Token);
        var before = Captures();

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await clock.Pass(15, limit.Token);
        await clock.Armed(35, limit.Token);
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        foreach (var look in (int[])[15, 35, 70, 140])
        {
            await clock.Pass(look, limit.Token);
        }

        await clock.Armed(350, limit.Token);   // the calm rhythm again
        Assert.Equal(before + 7, Captures());   // two for the first key, five for the second
        Assert.False(next.IsCompleted);
        await limit.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }

    private static string Lines(int from, int to) =>
        string.Join('\n', Enumerable.Range(from, to - from + 1).Select(static i => "line " + i.ToString(CultureInfo.InvariantCulture))) + "\n";

    private static CancellationTokenSource Limit()
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        return limit;
    }

    private static async Task<TerminalFrame> Until(IAsyncEnumerator<TerminalFrame> frames, Func<TerminalFrame, bool> wanted)
    {
        do
        {
            Assert.True(await frames.MoveNextAsync());
        }
        while (!wanted(frames.Current));

        return frames.Current;
    }

    private RexTerminalPaneSource Rex(TimeProvider clock) => new(new ProcessToolRunner(), name => name == "PATH" ? _bin : null, systemFolders: [], clock);

    /// <summary>A clock the test moves, which also tells the waits the pane starts, in order.</summary>
    private sealed class ArmedClock(TimeSpan? ignored = null) : FakeTimeProvider
    {
        private readonly Channel<TimeSpan> _waits = Channel.CreateUnbounded<TimeSpan>();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            if (dueTime != ignored)
            {
                _ = _waits.Writer.TryWrite(dueTime);   // after the timer is there, so moving the clock now ends this wait
            }

            return timer;
        }

        /// <summary>Returns once the pane waits <paramref name="milliseconds"/>.</summary>
        public async Task Armed(int milliseconds, CancellationToken cancellationToken) =>
            Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), await _waits.Reader.ReadAsync(cancellationToken));

        /// <summary>Lets the wait of <paramref name="milliseconds"/> pass once the pane has started it.</summary>
        public async Task Pass(int milliseconds, CancellationToken cancellationToken)
        {
            await Armed(milliseconds, cancellationToken);
            Advance(TimeSpan.FromMilliseconds(milliseconds));
        }
    }
}
