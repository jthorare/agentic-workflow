using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// Regression tests for GH-5724:
/// 1) SendKey/SendText/Paste must release _kick so the next capture runs immediately instead of waiting for the poll interval.
/// 2) Resize followed by DisposeAsync must restore window-size (e.g. latest) instead of leaving it at manual.
/// </summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxTerminalPaneSourceRegressionTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private readonly string _scratch = Directory.CreateTempSubdirectory("aw-tmux-reg-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_scratch, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task Input_burst_preserves_send_order_and_leaves_only_one_capture_pending()
    {
        var logPath = Path.Combine(_scratch, "burst.log");
        await using var pane = await OpenFakePane(logPath);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(5));
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());

        // Consume the attention wake first. Hidden panes have no periodic tick.
        pane.Attend(PaneAttention.Hidden);
        Assert.True(await frames.MoveNextAsync());
        var before = await CountLinesContainingAsync(logPath, "capture-pane");

        // Pause at yield return until all three sends complete.
        Assert.True((await pane.SendText("a", Token)).IsSuccess);
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        Assert.True((await pane.SendText("b", Token)).IsSuccess);
        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.Collection(
            lines.Where(static line => line.Contains("send-keys", StringComparison.Ordinal)),
            static line => Assert.EndsWith("send-keys -t %1 -l -- a", line, StringComparison.Ordinal),
            static line => Assert.EndsWith("send-keys -t %1 Enter", line, StringComparison.Ordinal),
            static line => Assert.EndsWith("send-keys -t %1 -l -- b", line, StringComparison.Ordinal));

        Assert.True(await frames.MoveNextAsync());
        stop.CancelAfter(TimeSpan.FromMilliseconds(300));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => frames.MoveNextAsync().AsTask());
        Assert.Equal(before + 1, await CountLinesContainingAsync(logPath, "capture-pane"));
    }

    [Theory]
    [InlineData(PaneAttention.Hidden, 1)]
    [InlineData(PaneAttention.Visible, 2)]
    public async Task SendKey_wakes_an_unchanged_pane_and_retries_once_only_when_visible(PaneAttention attention, int expectedCaptures)
    {
        var logPath = Path.Combine(_scratch, "tmux.log");
        await using var pane = await OpenFakePane(logPath);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(5));
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());

        // Consume the attention wake. The fake repeats this second frame for every subsequent capture.
        await File.WriteAllTextAsync(logPath + ".frozen", string.Empty, Token);
        pane.Attend(attention);
        Assert.True(await frames.MoveNextAsync());
        var before = await CountLinesContainingAsync(logPath, "capture-pane");
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        // Give the retry time to finish even when starting the fake tmux process is slow.
        // Check for extra reads before the visible pane's next 200 ms periodic poll.
        var pending = frames.MoveNextAsync().AsTask();
        _ = await WaitForCaptureIncreaseAsync(logPath, before + expectedCaptures - 1);
        stop.CancelAfter(TimeSpan.FromMilliseconds(attention == PaneAttention.Hidden ? 500 : 100));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(before + expectedCaptures, await CountLinesContainingAsync(logPath, "capture-pane"));
    }

    [Fact]
    public async Task DisposeAsync_after_Resize_restores_window_size()
    {
        var logPath = Path.Combine(_scratch, "tmux.log");
        var pane = await OpenFakePane(logPath);

        var resized = await pane.Resize(new HostSize(100, 30), Token);
        Assert.True(resized.IsSuccess);

        await pane.DisposeAsync();

        var lines = File.Exists(logPath) ? await File.ReadAllLinesAsync(logPath, Token) : [];
        Assert.Contains(lines, static line => line.Contains("window-size", StringComparison.Ordinal) && line.Contains("latest", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DisposeAsync_after_Resize_gives_the_window_its_old_size_back()
    {
        var logPath = Path.Combine(_scratch, "tmux-size.log");
        var pane = await OpenFakePane(logPath, factsLine: "0 0 80 24 0 0 0 0 2000 12345 0 0");

        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);
        Assert.True((await pane.Resize(new HostSize(100, 40), Token)).IsSuccess);
        await pane.DisposeAsync();

        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.Equal(
            [
                "resize-window -t " + Session + " -x 45 -y 30",
                "resize-window -t " + Session + " -x 100 -y 40",
                "resize-window -t " + Session + " -x 200 -y 50",
                "set-option -w -t " + Session + " window-size latest",
            ],
            SizeCalls(lines),
            StringComparer.Ordinal);
    }

    [Fact]
    public async Task DisposeAsync_leaves_a_size_another_viewer_gave_the_window()
    {
        var logPath = Path.Combine(_scratch, "tmux-other.log");
        var pane = await OpenFakePane(logPath, factsLine: "0 0 80 24 0 0 0 0 2000 12345 0 0");

        Assert.True((await pane.Resize(new HostSize(45, 30), Token)).IsSuccess);
        await File.WriteAllTextAsync(logPath + ".size", "120 36\n", Token);
        await pane.DisposeAsync();

        var lines = await File.ReadAllLinesAsync(logPath, Token);
        // no 'window-size latest' either: a client's size would take the place of theirs (#6042)
        Assert.Equal(["resize-window -t " + Session + " -x 45 -y 30"], SizeCalls(lines), StringComparer.Ordinal);
    }

    private static IEnumerable<string> SizeCalls(IEnumerable<string> lines) =>
        lines.Where(static line => line.Contains("resize-window", StringComparison.Ordinal) || line.Contains("set-option", StringComparison.Ordinal))
            .Select(static line => line[line.IndexOf(line.Contains("resize-window", StringComparison.Ordinal) ? "resize-window" : "set-option", StringComparison.Ordinal)..]);

    [Fact]
    public async Task Wheel_on_normal_screen_with_history_adjusts_scrollback_and_wakes_capture()
    {
        var logPath = Path.Combine(_scratch, "tmux-normal.log");
        await using var pane = await OpenFakePane(logPath, factsLine: "0 0 80 24 0 0 0 100 2000 12345 0 0");

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(5));
        await using var frames = pane.Frames(stop.Token).GetAsyncEnumerator(stop.Token);
        Assert.True(await frames.MoveNextAsync());
        Assert.Equal((0, 100), (frames.Current.Back, frames.Current.Hist));

        Assert.True((await pane.Wheel(3, col: 10, row: 5, Token)).IsSuccess);
        Assert.True(await frames.MoveNextAsync());
        Assert.Equal(3, frames.Current.Back);

        Assert.True((await pane.Wheel(-3, col: 10, row: 5, Token)).IsSuccess);
        Assert.True(await frames.MoveNextAsync());
        Assert.Equal(0, frames.Current.Back);

        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.Contains(lines, static line => line.Contains("capture-pane -e -p -t %1 -S -3 -E 20", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, static line => line.Contains("send-keys", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Wheel_on_alternate_screen_with_sgr_mouse_forwards_sgr_wheel_sequences()
    {
        var logPath = Path.Combine(_scratch, "tmux-alt-sgr.log");
        await using var pane = await OpenFakePane(logPath, factsLine: "0 0 80 24 0 1 0 0 2000 12345 1 1");

        Assert.True((await pane.Wheel(3, col: 12, row: 8, Token)).IsSuccess);
        Assert.True((await pane.Wheel(-6, col: 12, row: 8, Token)).IsSuccess);

        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.Contains(lines, static line => line.Contains("#{pane_in_mode}  send-keys -t %1 -H 1b 5b 3c 36 34 3b 31 32 3b 38 4d", StringComparison.Ordinal));
        Assert.Contains(lines, static line => line.Contains("#{pane_in_mode}  send-keys -t %1 -H 1b 5b 3c 36 35 3b 31 32 3b 38 4d 1b 5b 3c 36 35 3b 31 32 3b 38 4d", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Wheel_on_alternate_screen_without_mouse_reporting_forwards_up_and_down_keys()
    {
        var logPath = Path.Combine(_scratch, "tmux-alt-keys.log");
        await using var pane = await OpenFakePane(logPath, factsLine: "0 0 80 24 0 1 0 0 2000 12345 0 0");

        Assert.True((await pane.Wheel(2, col: 10, row: 5, Token)).IsSuccess);
        Assert.True((await pane.Wheel(-1, col: 10, row: 5, Token)).IsSuccess);

        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.Equal(2, lines.Count(static line => line.Contains("send-keys -t %1 Up", StringComparison.Ordinal)));
        Assert.Equal(1, lines.Count(static line => line.Contains("send-keys -t %1 Down", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Wheel_on_normal_screen_without_history_or_mouse_is_a_no_op()
    {
        var logPath = Path.Combine(_scratch, "tmux-empty.log");
        await using var pane = await OpenFakePane(logPath, factsLine: "0 0 80 24 0 0 0 0 2000 12345 0 0");

        Assert.True((await pane.Wheel(3, col: 10, row: 5, Token)).IsSuccess);

        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.DoesNotContain(lines, static line => line.Contains("send-keys", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]    // tmux answers with no number
    [InlineData("?")]   // and fails: the script exits with the file's length
    public async Task Nothing_is_sent_while_tmux_does_not_say_which_server_answers(string answer)
    {
        var logPath = Path.Combine(_scratch, "unclear.log");
        var pane = await OpenFakePane(logPath);
        Assert.True((await pane.Resize(new HostSize(100, 30), Token)).IsSuccess);
        await File.WriteAllTextAsync(logPath + ".unclear", answer, Token);
        await File.WriteAllTextAsync(logPath, string.Empty, Token);

        Result<Unit>[] sent =
        [
            await pane.SendKey("Enter", Token),
            await pane.SendText("a", Token),
            await pane.Paste("b", Token),
            await pane.Resize(new HostSize(90, 20), Token),
        ];
        await pane.DisposeAsync();   // puts the size back

        Assert.All(sent, static result => Assert.Equal(SindriErrors.AgentPaneUnknown.Code, result.Match(static _ => string.Empty, static error => error.Code)));
        var lines = await File.ReadAllLinesAsync(logPath, Token);
        Assert.DoesNotContain(lines, static line => line.Contains("send-keys", StringComparison.Ordinal) || line.Contains("load-buffer", StringComparison.Ordinal) || line.Contains("paste-buffer", StringComparison.Ordinal)
            || line.Contains("resize-window", StringComparison.Ordinal) || line.Contains("set-option", StringComparison.Ordinal));
    }

    private async ValueTask<IOpenTerminalPane> OpenFakePane(string logPath, string factsLine = "0 0 80 24 0 0 0 0 0 2000 12345")
    {
        var fakeTmux = CreateFakeTmux(logPath, factsLine);
        var options = new TmuxHostOptions("unused-socket") with { Executable = fakeTmux };
        var source = new TmuxTerminalPaneSource(
            options,
            new OneTarget(new TerminalTarget(options.Socket, SocketIsPath: false, Session, "%1", Foreign: false)));

        var opened = await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), size: null, Token);
        Assert.True(opened.IsSuccess);
        return opened.Value;
    }

    private static async ValueTask<int> WaitForCaptureIncreaseAsync(string logPath, int capturesBefore)
    {
        for (var i = 0; i < 100; i++)
        {
            var current = await CountLinesContainingAsync(logPath, "capture-pane");
            if (current > capturesBefore)
            {
                return current;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
        }

        return await CountLinesContainingAsync(logPath, "capture-pane");
    }

    private string CreateFakeTmux(string logPath, string factsLine)
    {
        var script = Path.Combine(_scratch, "fake-tmux-" + Path.GetFileNameWithoutExtension(logPath));
        var body = string.Join(
            "\n",
            $"echo \"$*\" >> '{logPath}'",
            "case \" $* \" in",
            "  *\" resize-window \"*)",
            $"    while [ \"$1\" != -x ]; do shift; done; echo \"$2 $4\" > '{logPath}.size'",
            "    exit 0",
            "    ;;",
            "  *window_width*)",
            $"    if [ -f '{logPath}.size' ]; then echo \"$(cat '{logPath}.size') 12345\"; else echo '200 50 12345'; fi",
            "    exit 0",
            "    ;;",
            "  *\" %1 #{pid} \"*)",   // which server answers
            $"    if [ -f '{logPath}.unclear' ]; then cat '{logPath}.unclear'; exit $(wc -c < '{logPath}.unclear'); fi",
            $"    echo {factsLine.Split(' ')[9]}",   // the pid of the facts line: its tenth number
            "    exit 0",
            "    ;;",
            "  *\" display-message \"*)",
            $"    echo \"{factsLine}\"",
            "    exit 0",
            "    ;;",
            "  *\" capture-pane \"*)",
            $"    if [ -f '{logPath}.frozen' ]; then echo unchanged; else wc -l < '{logPath}'; fi",
            "    exit 0",
            "    ;;",
            "  *)",
            "    exit 0",
            "    ;;",
            "esac");
        _ = ExecutableScript.Write(script, body);
        return script;
    }

    private static async ValueTask<int> CountLinesContainingAsync(string path, string needle)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        var lines = await File.ReadAllLinesAsync(path, Token);
        return lines.Count(line => line.Contains(needle, StringComparison.Ordinal));
    }

    private sealed class OneTarget(Result<TerminalTarget> answer) : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }
}
