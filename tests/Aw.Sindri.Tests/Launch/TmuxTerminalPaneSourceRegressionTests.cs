using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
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
    public async Task SendKey_wakes_capture_immediately_without_waiting_for_poll_interval()
    {
        var logPath = Path.Combine(_scratch, "tmux.log");
        await using var pane = await OpenFakePane(logPath);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(5));

        var firstFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pump = Task.Run(async () =>
        {
            await foreach (var frame in pane.Frames(stop.Token))
            {
                _ = firstFrame.TrySetResult();
            }
        }, stop.Token);

        await firstFrame.Task.WaitAsync(TimeSpan.FromSeconds(2), Token);

        // Pause polling so only an explicit _kick.Release() can trigger another capture.
        pane.Attend(PaneAttention.Hidden);
        await Task.Delay(TimeSpan.FromMilliseconds(150), Token);

        var capturesBefore = await CountLinesContainingAsync(logPath, "capture-pane");
        var sent = await pane.SendKey("Enter", Token);
        Assert.True(sent.IsSuccess);

        var capturesAfter = await WaitForCaptureIncreaseAsync(logPath, capturesBefore);
        await stop.CancelAsync();
        try
        {
            await pump;
        }
        catch (OperationCanceledException)
        {
        }

        Assert.True(
            capturesAfter > capturesBefore,
            string.Create(CultureInfo.InvariantCulture, $"Expected SendKey to wake capture immediately, but capture-pane count stayed at {capturesBefore}."));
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

    private async ValueTask<IOpenTerminalPane> OpenFakePane(string logPath)
    {
        var fakeTmux = CreateFakeTmux(logPath);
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
        for (var i = 0; i < 25; i++)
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

    private string CreateFakeTmux(string logPath)
    {
        var script = Path.Combine(_scratch, "fake-tmux");
        var body = string.Join(
            "\n",
            $"echo \"$*\" >> '{logPath}'",
            "case \" $* \" in",
            "  *\" display-message \"*)",
            "    echo \"0 0 80 24 0 0 0 0 0 2000 12345\"",
            "    exit 0",
            "    ;;",
            "  *\" capture-pane \"*)",
            "    echo \"ready>\"",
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
