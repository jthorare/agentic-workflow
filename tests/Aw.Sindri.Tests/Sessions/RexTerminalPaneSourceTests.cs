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
public sealed partial class RexTerminalPaneSourceTests : IDisposable
{
#pragma warning disable MA0136 // a raw string with line ends is the readable form of this script
    private const string Stub = """
        dir=${0%/*}
        shift 3
        printf '%s\n' "$*" >> "$dir/calls"
        [ -e "$dir/dead" ] && exit 1
        case "$1" in
          version) echo "rex 1.0.2-preview.2" ;;
          api) /bin/cat "$dir/status.json" ;;
          block) /bin/cat "$dir/inspect.json" ;;
          capture) /bin/cat "$dir/screen" ;;
          send) /bin/cat > "$dir/typed" ;;
          send-key) printf '%s\n' "$6" >> "$dir/keys" ;;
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
        Assert.Equal(["version", "block inspect blk_1 --json", "api call server.status", "capture -s sess-9 -b blk_1 --format=vt --trim"], Calls);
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

    [Fact]
    public async Task A_rex_that_does_not_answer_is_snd_agent_020_not_gone()
    {
        await File.WriteAllTextAsync(Path.Combine(_bin, "dead"), string.Empty, Token);

        var opened = await Rex().Open(Ref(), size: null, Token);

        Assert.Equal("SND-AGENT-020", opened.Error.Code);
    }

    [Fact]
    public async Task A_rex_that_stops_answering_cancels_the_frames_as_a_call_that_took_too_long()
    {
        var opened = await Rex().Open(Ref(), size: null, Token);
        await using var pane = opened.Value;
        await File.WriteAllTextAsync(Path.Combine(_bin, "dead"), string.Empty, Token);
        await using var frames = pane.Frames(Token).GetAsyncEnumerator(Token);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await frames.MoveNextAsync());
    }

    [Fact]
    public async Task A_block_that_went_away_while_rex_answers_ends_the_frames()
    {
        var opened = await Rex().Open(Ref(), size: null, Token);
        await using var pane = opened.Value;
        File.Delete(Path.Combine(_bin, "screen"));
        await using var frames = pane.Frames(Token).GetAsyncEnumerator(Token);

        Assert.False(await frames.MoveNextAsync());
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

    [Fact]
    public async Task A_rex_block_says_it_is_not_resizable_and_a_size_leaves_the_block_alone()
    {
        await using var pane = (await Rex().Open(Ref(), size: null, Token)).Value;

        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);

        Assert.False(pane.Resizable);
        Assert.DoesNotContain(Calls, static c => c.Contains("resize", StringComparison.Ordinal));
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
