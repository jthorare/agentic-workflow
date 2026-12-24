using System.Threading.Channels;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// The Rex pane source (boards spec PR 4, F6) against a stub `rex` script: it captures with `rex capture`, types with `rex send` (text on standard input) and `rex send-key`,
/// attaches only to a live agent block, and shows any other block read-only. The stub writes each call's arguments to 'calls' beside itself; it runs with a PATH of its own
/// folder only, so it names /bin/cat in full.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class RexTerminalPaneSourceTests : IDisposable
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this script
    private const string Stub = """
        dir=${0%/*}
        shift 3
        printf '%s\n' "$*" >> "$dir/calls"
        case "$1" in
          version) echo "rex 1.0.2-preview.2" ;;
          block) /bin/cat "$dir/inspect.json" ;;
          capture) [ ! -f "$dir/slow" ] || { /bin/mkdir "$dir/reading" 2>/dev/null || : > "$dir/overlap"; /bin/sleep 0.3; /bin/rmdir "$dir/reading" 2>/dev/null; }
            /bin/cat "$dir/screen"; [ ! -f "$dir/spin" ] || printf 'spinner %s\n' "$$" ;;
          send) /bin/cat > "$dir/typed" ;;
          send-key) printf '%s\n' "$6" >> "$dir/keys"
            [ ! -f "$dir/echo" ] || { /bin/sleep "$(/bin/cat "$dir/after")"; /bin/mv "$dir/echo" "$dir/screen"; } >/dev/null 2>&1 & ;;
          *) exit 64 ;;
        esac
        """;
#pragma warning restore MA0136

    private readonly string _bin = Directory.CreateTempSubdirectory("aw-rex-pane").FullName;

    public RexTerminalPaneSourceTests()
    {
        _ = ExecutableScript.Write(Path.Combine(_bin, "rex"), Stub + "\n");
        Block("""{ "session_id": "sess-9", "kind": "agent", "state": "running" }""");
        Screen("claude> ready\nline two\n");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SessionRef Ref(string block = "blk_1") => new(AgentId.From("claude-code"), SessionId.From(block));

    private string[] Calls => File.Exists(Path.Combine(_bin, "calls")) ? File.ReadAllLines(Path.Combine(_bin, "calls")) : [];

    public void Dispose() => Directory.Delete(_bin, recursive: true);

    [Fact]
    public async Task A_live_agent_block_attaches_and_its_first_frame_is_the_capture()
    {
        var opened = await Rex().Open(Ref(), new HostSize(100, 30), Token);

        Assert.True(opened.IsSuccess, opened.IsError ? opened.Error.ToString() : null);
        await using var pane = opened.Value;
        Assert.False(pane.ReadOnly);
        Assert.Equal(("rex", "sess-9", "blk_1"), (pane.Host.Socket, pane.Host.Session, pane.Host.Pane));
        var frame = await First(pane);
        Assert.Equal(["claude> ready", "line two"], frame.Rows);
        Assert.Equal((1L, 100, 2, false), (frame.Seq, frame.Width, frame.Height, frame.Dead));
        Assert.Equal(["version", "block inspect blk_1 --json", "capture -s sess-9 -b blk_1 --format=vt --trim"], Calls);
    }

    [Fact]
    public async Task Text_goes_to_rex_send_on_standard_input_and_a_key_to_rex_send_key_then_the_screen_is_captured_at_once()
    {
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());

        Assert.True((await pane.SendText("--help; rm -rf", Token)).IsSuccess);
        Assert.Equal("--help; rm -rf", await File.ReadAllTextAsync(Path.Combine(_bin, "typed"), Token));
        Assert.True((await pane.Paste("pasted\ntext", Token)).IsSuccess);
        Assert.Equal("pasted\ntext", await File.ReadAllTextAsync(Path.Combine(_bin, "typed"), Token));
        Screen("claude> after the key\n");
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        while (!frames.Current.Rows.SequenceEqual(["claude> after the key"], StringComparer.Ordinal))
        {
            Assert.True(await frames.MoveNextAsync());
        }

        Assert.Equal(["enter"], await File.ReadAllLinesAsync(Path.Combine(_bin, "keys"), Token));
        Assert.Equal(2, Calls.Count(static c => c == "send -s sess-9 -b blk_1"));   // the text is never an argument
        Assert.Contains("send-key -s sess-9 -b blk_1 enter", Calls, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("0.03")]
    [InlineData("0.08")]
    [InlineData("0.2")]
    public async Task An_echo_that_comes_after_the_key_is_captured_without_waiting_for_the_next_tick(string seconds)
    {
        await using var pane = (await OnlyKeysCapture()).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        Echo("claude> echoed\n", seconds);

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        Assert.True(await frames.MoveNextAsync());
        Assert.Equal(["claude> echoed"], frames.Current.Rows);
    }

    [Fact]
    public async Task A_key_that_changes_nothing_is_looked_for_four_more_times_and_then_the_pane_rests()
    {
        await using var pane = (await OnlyKeysCapture()).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        var before = Captures();

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        while (Captures() < before + 5)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), stop.Token);
        }

        await Task.Delay(TimeSpan.FromMilliseconds(600), Token);
        Assert.Equal(before + 5, Captures());
        Assert.False(next.IsCompleted);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }

    [Fact]
    public async Task Keys_faster_than_slow_captures_never_overlap_two_and_do_not_queue_one_each()
    {
        await using var pane = (await OnlyKeysCapture()).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        var before = Captures();
        await File.WriteAllTextAsync(Path.Combine(_bin, "slow"), string.Empty, Token);

        for (var i = 0; i < 30; i++)
        {
            Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        }

        Screen("claude> after the last key\n");
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        Assert.True(await next);
        while (!frames.Current.Rows.SequenceEqual(["claude> after the last key"], StringComparer.Ordinal))
        {
            Assert.True(await frames.MoveNextAsync());
        }

        next = frames.MoveNextAsync().AsTask();
        // one capture queued for each of the 31 keys would take over 9 s at 300 ms each; one schedule is done in about 2 s
        await Task.Delay(TimeSpan.FromSeconds(4), Token);
        var settled = Captures();
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        Assert.Equal(settled, Captures());
        Assert.True(settled > before);
        Assert.False(File.Exists(Path.Combine(_bin, "overlap")));
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }

    [Fact]
    public async Task After_a_key_the_pane_is_captured_after_20_then_20_40_80_160_ms()
    {
        var clock = new ArmedClock();
        await using var pane = (await OnClock(clock)).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        await clock.Armed(TimeSpan.FromHours(1), stop.Token);
        var before = Captures();

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        foreach (var milliseconds in (int[])[20, 20, 40, 80, 160])   // the 20 ms between two captures, then the four looks
        {
            await clock.Armed(TimeSpan.FromMilliseconds(milliseconds), stop.Token);
            clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        }

        await clock.Armed(TimeSpan.FromHours(1), stop.Token);   // the calm rhythm again
        Assert.Equal(before + 5, Captures());
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }

    [Fact]
    public async Task Ten_keys_within_20_ms_make_one_capture_and_one_row_of_looks()
    {
        var clock = new ArmedClock();
        await using var pane = (await OnClock(clock)).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        await clock.Armed(TimeSpan.FromHours(1), stop.Token);
        var before = Captures();
        var spacing = TimeSpan.FromMilliseconds(20);

        for (var i = 0; i < 10; i++)   // the clock stands still: all ten keys are inside the 20 ms
        {
            Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        }

        await clock.Armed(spacing, stop.Token);
        Assert.Equal(before, Captures());
        Screen("claude> after the tenth key\n");
        clock.Advance(spacing);
        Assert.True(await next);
        Assert.Equal(["claude> after the tenth key"], frames.Current.Rows);

        // one more capture is pending for the other nine keys, not nine; it is the first of the four looks
        next = frames.MoveNextAsync().AsTask();
        await clock.Armed(spacing, stop.Token);   // the first look's wait, which the pending capture cuts short
        await clock.Armed(spacing, stop.Token);   // and its 20 ms after the capture before
        Assert.Equal(before + 1, Captures());
        clock.Advance(spacing);
        foreach (var milliseconds in (int[])[40, 80, 160])
        {
            await clock.Armed(TimeSpan.FromMilliseconds(milliseconds), stop.Token);
            clock.Advance(TimeSpan.FromMilliseconds(milliseconds));
        }

        await clock.Armed(TimeSpan.FromHours(1), stop.Token);
        Assert.Equal(before + 5, Captures());
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => next);
    }

    [Fact]
    public async Task A_screen_that_a_spinner_keeps_changing_still_shows_a_late_echo_without_waiting_for_the_next_tick()
    {
        await File.WriteAllTextAsync(Path.Combine(_bin, "spin"), string.Empty, Token);
        await using var pane = (await OnlyKeysCapture()).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        Echo("claude> echoed\n", "0.08");

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        do
        {
            Assert.True(await frames.MoveNextAsync());
        }
        while (!string.Equals(frames.Current.Rows[0], "claude> echoed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_pane_closed_between_two_close_captures_captures_no_more()
    {
        var pane = (await OnlyKeysCapture()).Value;
        using var stop = Limit();
        var pump = Task.Run(async () => { await foreach (var _ in pane.Frames(stop.Token)) { } }, Token);
        while (Captures() < 1)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), stop.Token);
        }

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pump);
        await pane.DisposeAsync();
        var after = Captures();
        await Task.Delay(TimeSpan.FromMilliseconds(600), Token);

        Assert.Equal(after, Captures());
    }

    [Fact]
    public async Task Real_rex_1_0_1_terminal_shell_block_attaches_interactively_and_slices_scrollback_to_viewport()
    {
        Block("""{ "session_id": "session:01a28a5d-7139-79b4-aa99-b2ae335b5d8c", "block": { "block_id": "blk_1", "flavor": "com.superlogical.terminal.shell", "placement": "placed" } }""");
        Screen(string.Join('\n', Enumerable.Range(1, 50).Select(static i => "line " + i.ToString(System.Globalization.CultureInfo.InvariantCulture))) + "\n");

        var opened = await Rex().Open(Ref(), new HostSize(100, 10), Token);

        Assert.True(opened.IsSuccess, opened.IsError ? opened.Error.ToString() : null);
        await using var pane = opened.Value;
        Assert.False(pane.ReadOnly);
        var frame = await First(pane);
        Assert.Equal(10, frame.Rows.Count);
        Assert.Equal("line 41", frame.Rows[0]);
        Assert.Equal("line 50", frame.Rows[^1]);
    }

    [Fact]
    public async Task A_key_outside_the_list_and_text_over_4_KiB_never_run_rex()
    {
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        var before = Calls.Length;

        Assert.True((await pane.SendKey("--autostart=true", Token)).IsError);
        Assert.True((await pane.SendText(new string('x', 4097), Token)).IsError);
        Assert.True((await pane.Resize(new HostSize(10, 2), Token)).IsError);
        Assert.True((await pane.Resize(new HostSize(120, 36), Token)).IsSuccess);
        Assert.True((await pane.Scroll(5, Token)).IsSuccess);

        Assert.Equal(before, Calls.Length);
    }

    [Theory]
    [InlineData("""{ "session_id": "sess-9", "kind": "shell", "state": "running" }""")]   // not an agent block
    [InlineData("""{ "session_id": "sess-9", "kind": "agent", "state": "exited" }""")]    // an agent block that ended
    [InlineData("""{ "session_id": "sess-9" }""")]                                          // an answer that names neither
    [InlineData("""{ "session_id": "sess-9", "block": { "kind": "agent", "state": "running" } }""")]   // nested fields never count
    public async Task A_block_that_is_not_a_live_agent_block_opens_read_only_and_never_types(string inspect)
    {
        Block(inspect);

        var opened = await Rex().Open(Ref(), size: null, Token);

        Assert.True(opened.IsSuccess, opened.IsError ? opened.Error.ToString() : null);
        await using var pane = opened.Value;
        Assert.True(pane.ReadOnly);
        Assert.Equal(["claude> ready", "line two"], (await First(pane)).Rows);   // the preview still shows the screen
        Assert.Equal("SND-BOARD-005", (await pane.SendKey("Enter", Token)).Error.Code);
        Assert.Equal("SND-BOARD-005", (await pane.SendText("hi", Token)).Error.Code);
        Assert.Equal("SND-BOARD-005", (await pane.Paste("hi", Token)).Error.Code);
        Assert.DoesNotContain(Calls, static c => c.StartsWith("send", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(_bin, "typed")));
    }

    [Fact]
    public async Task A_block_rex_does_not_know_is_snd_agent_016()
    {
        File.Delete(Path.Combine(_bin, "inspect.json"));

        var opened = await Rex().Open(Ref(), size: null, Token);

        Assert.Equal("SND-AGENT-016", opened.Error.Code);
        Assert.DoesNotContain(Calls, static c => c.StartsWith("capture", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("-S")]
    [InlineData("--json")]
    public async Task A_flag_shaped_id_never_starts_rex(string block)
    {
        var opened = await Rex().Open(Ref(block), size: null, Token);

        Assert.Equal("SND-AGENT-015", opened.Error.Code);
        Assert.Empty(Calls);
    }

    [Fact]
    public async Task No_rex_on_the_path_is_snd_agent_015()
    {
        var source = new RexTerminalPaneSource(new ProcessToolRunner(), static name => name == "PATH" ? "/nonexistent-aw-rex-dir" : null, systemFolders: []);

        Assert.Equal("SND-AGENT-015", (await source.Open(Ref(), size: null, Token)).Error.Code);
    }

    [Fact]
    public async Task A_pane_off_screen_is_not_captured_until_it_shows_again()
    {
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();   // keeps the pump running: it is the reader that drives the captures

        pane.Attend(PaneAttention.Hidden);
        await Task.Delay(TimeSpan.FromMilliseconds(400), Token);   // the one capture the change of attention made is over
        var before = Captures();
        Screen("claude> changed while hidden\n");
        await Task.Delay(TimeSpan.FromMilliseconds(700), Token);   // ten ticks of a focused pane
        Assert.Equal(before, Captures());
        Assert.False(next.IsCompleted);

        pane.Attend(PaneAttention.Visible);
        Assert.True(await next);
        Assert.Equal(["claude> changed while hidden"], frames.Current.Rows);
    }

    // A tick of an hour: after the first frame only a key can make the source capture.
    private async Task<Result<IOpenTerminalPane>> OnlyKeysCapture() =>
        await new RexTerminalPaneSource(new ProcessToolRunner(), name => name == "PATH" ? _bin : null, systemFolders: [], tick: TimeSpan.FromHours(1)).Open(Ref(), size: null, Token);

    private async Task<Result<IOpenTerminalPane>> OnClock(TimeProvider clock) =>
        await new RexTerminalPaneSource(new ProcessToolRunner(), name => name == "PATH" ? _bin : null, systemFolders: [], tick: TimeSpan.FromHours(1), clock).Open(Ref(), size: null, Token);

    private static CancellationTokenSource Limit()
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        return limit;
    }

    private void Echo(string screen, string seconds)
    {
        File.WriteAllText(Path.Combine(_bin, "after"), seconds);
        File.WriteAllText(Path.Combine(_bin, "echo"), screen);
    }

    private int Captures() => Calls.Count(static c => c == "capture -s sess-9 -b blk_1 --format=vt --trim");

    private RexTerminalPaneSource Rex() => new(new ProcessToolRunner(), name => name == "PATH" ? _bin : null, systemFolders: []);   // no system folder, so a rex installed on this box can't answer

    private void Block(string json) => File.WriteAllText(Path.Combine(_bin, "inspect.json"), json);

    private void Screen(string text) => File.WriteAllText(Path.Combine(_bin, "screen"), text);

    private static async Task<TerminalFrame> First(IOpenTerminalPane pane)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        await using var frames = pane.Frames(limit.Token).GetAsyncEnumerator(limit.Token);
        Assert.True(await frames.MoveNextAsync());
        return frames.Current;
    }

    /// <summary>A clock the test moves, which also tells each wait the pane starts, in order.</summary>
    private sealed class ArmedClock : FakeTimeProvider
    {
        private readonly Channel<TimeSpan> _waits = Channel.CreateUnbounded<TimeSpan>();

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _ = _waits.Writer.TryWrite(dueTime);   // after the timer is there, so moving the clock now ends this wait
            return timer;
        }

        public async Task Armed(TimeSpan wait, CancellationToken cancellationToken) => Assert.Equal(wait, await _waits.Reader.ReadAsync(cancellationToken));
    }
}
