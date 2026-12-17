using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>
/// Two panes on one real tmux server (boards spec PR 4): each pastes through its own buffer, so pastes made at the same time never land in the other pane, and a pane
/// off screen is not captured until it shows again, and ends instead of showing another session when the tmux server was restarted meanwhile. Heavy: it starts tmux.
/// </summary>
[Lane(TestLane.Heavy)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxPanePasteAndRateTests : IDisposable
{
    private const string Left = "sindri-abcd1234";
    private const string Right = "sindri-abcd5678";
    private const int Rounds = 5;   // five pastes stay on the prompt's row of 120 columns, so no paste is split over two rows
    private readonly PrivateTmux _tmux = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _tmux.Dispose();

    [Fact]
    public async Task Pastes_into_two_panes_at_once_each_land_in_their_own_pane()
    {
        await using var left = await Open(Left);
        await using var right = await Open(Right);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        var (leftSeen, leftPump) = Watch(left, stop.Token);
        var (rightSeen, rightPump) = Watch(right, stop.Token);

        for (var round = 0; round < Rounds; round++)
        {
            var both = await Task.WhenAll(
                left.Paste(Round("left", round), Token).AsTask(),
                right.Paste(Round("right", round), Token).AsTask());
            Assert.All(both, static pasted => Assert.True(pasted.IsSuccess));
        }

        await Until(() => Shows(leftSeen, Round("left", Rounds - 1)) && Shows(rightSeen, Round("right", Rounds - 1)), stop.Token);
        await stop.CancelAsync();
        await Task.WhenAll(leftPump, rightPump);

        Assert.False(Shows(leftSeen, "right-paste"));
        Assert.False(Shows(rightSeen, "left-paste"));
        Assert.Equal(string.Empty, _tmux.Run("list-buffers")?.Trim());   // '-d' dropped each pane's buffer after its paste
    }

    // The buffer is loaded before tmux looks for the pane, so a paste that fails there must take its text back out of the server.
    [Fact]
    public async Task A_paste_into_a_pane_that_is_gone_leaves_no_text_in_the_server()
    {
        await using var left = await Open(Left);
        await using var right = await Open(Right);   // keeps the server up
        Assert.NotNull(_tmux.Run("kill-session", "-t", "=" + Left));

        Assert.True((await left.Paste("a-token-in-the-clipboard", Token)).IsError);

        Assert.Equal(string.Empty, _tmux.Run("list-buffers")?.Trim());
    }

    [Fact]
    public async Task A_cancelled_paste_leaves_no_text_in_the_server()
    {
        var pasting = Path.Combine(_tmux.Scratch, "pasting");
        var slow = Path.Combine(_tmux.Scratch, "slow-tmux");
        await File.WriteAllTextAsync(slow, "#!/bin/sh\ncase \" $* \" in *\" paste-buffer \"*) : > '" + pasting + "'; exec sleep 30;; esac\nexec tmux \"$@\"\n", Token);
        File.SetUnixFileMode(slow, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await using var pane = await Open(Left, options: _tmux.Options with { Executable = slow });
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var paste = pane.Paste("a-token-in-the-clipboard", cancel.Token).AsTask();
        await Until(() => File.Exists(pasting), Token);
        await cancel.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => paste);
        Assert.Equal(string.Empty, _tmux.Run("list-buffers")?.Trim());
    }

    [Fact]
    public async Task A_pane_off_screen_is_not_captured_until_it_shows_again()
    {
        await using var pane = await Open(Left);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        var (seen, pump) = Watch(pane, stop.Token);
        await Until(() => Shows(seen, "ready>"), stop.Token);

        pane.Attend(PaneAttention.Hidden);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Token);   // the one capture the change of attention made is over
        var before = seen.Count;
        Assert.NotNull(_tmux.Run("send-keys", "-t", Left, "-l", "--", "typed-while-hidden"));
        await Task.Delay(TimeSpan.FromMilliseconds(700), Token);   // ten ticks of a focused pane, three of a visible one
        Assert.Equal(before, seen.Count);

        pane.Attend(PaneAttention.Visible);
        await Until(() => Shows(seen, "typed-while-hidden"), stop.Token);
        await stop.CancelAsync();
        await pump;
    }

    [Fact]
    public async Task A_pane_paused_off_screen_ends_when_another_tmux_server_took_its_socket()
    {
        await using var pane = await Open(Left);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        stop.CancelAfter(TimeSpan.FromSeconds(20));
        var (seen, pump) = Watch(pane, stop.Token);
        await Until(() => Shows(seen, "ready>"), stop.Token);

        pane.Attend(PaneAttention.Hidden);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Token);   // the one capture the change of attention made is over
        _ = _tmux.Run("kill-server");
        await using var other = await Open(Left, "second> ");   // a new server on the same socket: the same name and pane id are another session's now

        pane.Attend(PaneAttention.Visible);
        await pump;

        Assert.False(stop.IsCancellationRequested);   // the stream ended by itself (the socket closes with 4016), not by the test's deadline
        Assert.False(Shows(seen, "second>"));
        Assert.True((await pane.SendText("typed-into-the-wrong-pane", Token)).IsError);
    }

    private static string Round(string side, int round) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{side}-paste-{round}.");

    private static bool Shows(ConcurrentQueue<TerminalFrame> seen, string text) => seen.Any(f => f.Rows.Any(r => r.Contains(text, StringComparison.Ordinal)));

    private static (ConcurrentQueue<TerminalFrame> Seen, Task Pump) Watch(IOpenTerminalPane pane, CancellationToken stop)
    {
        var seen = new ConcurrentQueue<TerminalFrame>();
        var pump = Task.Run(
            async () =>
            {
                try
                {
                    await foreach (var frame in pane.Frames(stop))
                    {
                        seen.Enqueue(frame);
                    }
                }
                catch (OperationCanceledException)
                {
                    // the test is done reading
                }
            },
            CancellationToken.None);
        return (seen, pump);
    }

    private static async Task Until(Func<bool> met, CancellationToken stop)
    {
        while (!met())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(25), stop);
        }
    }

    private async Task<IOpenTerminalPane> Open(string name, string prompt = "ready> ", TmuxHostOptions? options = null)
    {
        var host = new TmuxSessionHost(_tmux.Options);
        var session = new HostSession(name, _tmux.Scratch, ["sh", "-c", "printf '" + prompt + "'; cat"], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Size = new HostSize(120, 36),
        };
        Assert.True((await host.Start(session, TimeSpan.FromSeconds(4), CancellationToken.None)).IsSuccess);
        var source = new TmuxTerminalPaneSource(options ?? _tmux.Options, new OneTarget(new TerminalTarget(_tmux.Options.Socket, SocketIsPath: false, name, name, Foreign: false)));
        return (await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From("live")), size: null, Token)).Value;
    }

    private sealed class OneTarget(Result<TerminalTarget> answer) : ITerminalPaneLocator
    {
        public ValueTask<Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) => ValueTask.FromResult(answer);
    }
}
