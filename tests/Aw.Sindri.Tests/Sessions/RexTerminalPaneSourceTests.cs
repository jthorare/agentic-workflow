using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;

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
    public void After_a_key_the_pane_waits_20_40_80_160_ms_and_then_takes_the_calm_rhythm()
    {
        var chase = new RexTerminalPaneSource.EchoChase();
        int?[] Waits(int key, int count) => [.. Enumerable.Range(0, count).Select(_ => (int?)chase.After(key)?.TotalMilliseconds)];
        int?[] calm = [null];
        int?[] row = [20, 40, 80, 160, null, null];
        int?[] begun = [20, 40];

        Assert.Equal(calm, Waits(0, 1));      // nothing typed yet
        Assert.Equal(begun, Waits(1, 2));
        Assert.Equal(row, Waits(2, 6));       // a new key starts the row again
        Assert.Equal(row, Waits(3, 6));
    }

    [Fact]
    public async Task Ten_keys_in_a_row_leave_one_row_of_looks_and_show_the_last_echo()
    {
        await using var pane = (await OnlyKeysCapture()).Value;
        using var stop = Limit();
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        var next = frames.MoveNextAsync().AsTask();
        var before = Captures();
        var started = TimeProvider.System.GetTimestamp();

        for (var i = 0; i < 9; i++)
        {
            Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        }

        Echo("claude> after the tenth key\n", "0.08");
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        var sent = Captures();
        Assert.True(await next);
        while (!frames.Current.Rows.SequenceEqual(["claude> after the tenth key"], StringComparer.Ordinal))
        {
            Assert.True(await frames.MoveNextAsync());
        }

        next = frames.MoveNextAsync().AsTask();
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        var captured = Captures();
        var mostByTheSpacing = (int)(TimeProvider.System.GetElapsedTime(started).TotalMilliseconds / 20) + 1;
        Assert.InRange(captured - before, 1, mostByTheSpacing);
        // after the tenth key: the capture being read, the one the key asks for and four looks
        Assert.InRange(captured - sent, 1, 6);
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

    // The most that six panes cost while somebody types as fast as the calls go: the typed pane starts a capture at most each 20 ms (50 a
    // second), and each of the five others on screen one each 1.5 s. That is 54 captures a second.
    [Fact]
    public async Task Six_panes_with_fast_typing_start_at_most_54_captures_a_second()
    {
        const double TypedPerSecond = 50;
        const double RestingPerSecond = 1 / 1.5;
        var panes = new List<IOpenTerminalPane>();
        using var stop = Limit();
        var pumps = new List<Task>();
        var started = TimeProvider.System.GetTimestamp();
        for (var i = 0; i < 6; i++)
        {
            var pane = (await Rex().Open(Ref("blk_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)), size: null, Token)).Value;
            pane.Attend(i == 0 ? PaneAttention.Focused : PaneAttention.Visible);
            panes.Add(pane);
            pumps.Add(Task.Run(async () => { await foreach (var _ in pane.Frames(stop.Token)) { } }, Token));
        }

        var typing = TimeProvider.System.GetTimestamp();
        var keys = 0;
        while (TimeProvider.System.GetElapsedTime(typing) < TimeSpan.FromSeconds(1))
        {
            Assert.True((await panes[0].SendKey("Enter", Token)).IsSuccess);
            keys++;
        }

        var captured = Calls.Count(static c => c.StartsWith("capture ", StringComparison.Ordinal));
        var seconds = TimeProvider.System.GetElapsedTime(started).TotalSeconds;
        var most = (seconds * TypedPerSecond) + 1 + (5 * ((seconds * RestingPerSecond) + 1));
        Assert.True(captured <= most, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{captured} captures in {seconds:0.00} s with {keys} keys"));
        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.WhenAll(pumps));
        foreach (var pane in panes)
        {
            await pane.DisposeAsync();
        }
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
}
