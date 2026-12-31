using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Type, pause, Enter: the pause on a fake clock, and the nudge on a private tmux server.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxSessionHostTypingTests : IDisposable
{
    private static readonly HostRef _session = new(HostKind.Tmux, "snd-typing");
    private readonly PrivateTmux _tmux = new();
    private readonly PauseClock _clock = new();

    public void Dispose()
    {
        _tmux.Dispose();
        _clock.Dispose();
    }

    [Fact(Timeout = 30_000)]
    public async Task Enter_is_sent_only_after_the_pause()
    {
        var (host, log) = Recording();

        var send = host.SendReply(_session, "hello", TestContext.Current.CancellationToken).AsTask();
        await _clock.Paused();
        _clock.Advance(TimeSpan.FromMilliseconds(499));
        Expect.True(!send.IsCompleted && Keys(log).Length == 1);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await _clock.Paused();
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Expect.Equal(CardReplySend.Sent, await send);
        Expect.True(Keys(log) is [var typed, var entered] && typed.EndsWith("-l -- hello", StringComparison.Ordinal) && entered.EndsWith(" Enter", StringComparison.Ordinal));
    }

    [Fact(Timeout = 30_000)]
    public async Task A_reply_cancelled_in_the_pause_is_unknown()
    {
        var (host, log) = Recording();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var send = host.SendReply(_session, "hello", stop.Token).AsTask();
        await _clock.Paused();
        await stop.CancelAsync();

        Expect.Equal(CardReplySend.Unknown, await send);
        _ = Assert.Single(Keys(log));
    }

    // why: a line typed between a reply's text and its Enter reaches the agent as one message with it (issue 5823)
    [Fact(Timeout = 30_000)]
    public async Task A_nudge_waits_until_a_reply_has_sent_its_Enter()
    {
        var (host, log) = Recording();
        var reply = host.SendReply(_session, "hello", TestContext.Current.CancellationToken).AsTask();
        await _clock.Paused();

        var nudge = host.SendLine(_session, "carry on", TestContext.Current.CancellationToken).AsTask();
        var typedInThePause = await _clock.PausedWithin(TimeSpan.FromSeconds(2));

        Assert.False(typedInThePause);
        _ = Assert.Single(Keys(log));
        Assert.True(host.Typing(_session));
        for (var pause = 0; pause < 2; pause++)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(500));
            await _clock.Paused();   // the reply's read-back, then the nudge's own pause
        }

        Assert.Equal(CardReplySend.Sent, await reply);
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        Assert.True(await nudge);
        Assert.False(host.Typing(_session));
        var keys = Keys(log);
        Assert.Equal(4, keys.Length);
        Assert.EndsWith("-l -- hello", keys[0], StringComparison.Ordinal);
        Assert.EndsWith(" Enter", keys[1], StringComparison.Ordinal);
        Assert.EndsWith("-l -- carry on", keys[2], StringComparison.Ordinal);
        Assert.EndsWith(" Enter", keys[3], StringComparison.Ordinal);
    }

    // screens as Codex 0.179 drew them; the Claude Code ones use its '❯' mark in the same frame
    [Theory(Timeout = 30_000)]
    [InlineData("───\n› Ask Codex to do anything\n───\n  model · dir · hello there\n", CardReplySend.Sent)]
    [InlineData("› hello there\n───\n❯ \n───\n", CardReplySend.Sent)]
    [InlineData("───\n› hello there\n\n───\n  model · dir\n", CardReplySend.Unknown)]
    [InlineData("───\n❯ hello\n  there\n───\n", CardReplySend.Unknown)]
    [InlineData("───\n› [Pasted Content 1500 chars]\n───\n", CardReplySend.Unknown)]
    [InlineData("› 1. fix it\n  2. test it\n\n───\n› \n───\n", CardReplySend.Sent)]
    [InlineData("❯ 1. fix it\n\n───\n❯ \n───\n", CardReplySend.Sent)]
    [InlineData("│ > hello there │\n", CardReplySend.Unchecked)]
    [InlineData("\u203a 1. fix it\n  2. test it\n\n  Done.\n\n\u203a \n  model \u00b7 dir\n", CardReplySend.Unchecked)]   // an input box with no rule
    public async Task A_reply_is_sent_only_when_the_input_box_let_go_of_it(string screen, CardReplySend expected)
    {
        var mark = screen.Contains('\u276F', StringComparison.Ordinal) ? '\u276F' : '\u203A';
        var (host, _) = Recording($"\u2500\u2500\u2500\n{mark} \n\u2500\u2500\u2500\n  -- INSERT --\n", screen, mark);

        var send = host.SendReply(_session, "hello there", TestContext.Current.CancellationToken).AsTask();
        for (var pause = 0; pause < 2; pause++)
        {
            await _clock.Paused();
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }

        Assert.Equal(expected, await send);
    }

    [Theory(Timeout = 30_000)]
    [InlineData("  merge main, strict build and your own classes, push once and\n  send me the head.", 2, CardReplySend.Sent, 2)]
    [InlineData("  unrelated text standing at the bottom of the scrolled box.", 4, CardReplySend.Unknown, 1)]
    public async Task A_long_reply_in_a_scrolled_box_gets_enter_only_when_its_end_matches(string body, int pauses, CardReplySend expected, int expectedKeys)
    {
        const string line =
            "Please finish the card cleanly: rebase onto origin/main, verify every analyzer rule, " +
            "merge main, strict build and your own classes, push once and send me the head.";
        var scrolled = "─── ↑ 3 more ────────────────────────\n" + body + "\n─────────────────────────────────────\n";
        var (host, log) = Recording("───\n❯ \n───\n  -- INSERT --\n", "───\n❯ \n───\n", '\u276F', scrolled);

        var send = host.SendReply(_session, line, TestContext.Current.CancellationToken).AsTask();
        for (var pause = 0; pause < pauses; pause++)
        {
            await _clock.Paused();
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }

        Assert.Equal(expected, await send);
        Assert.Equal(expectedKeys, Keys(log).Length);
    }

    // Claude Code's permission prompt and Codex's approval prompt
    [Theory(Timeout = 30_000)]
    [InlineData("───\n Bash command\n\n Do you want to proceed?\n ❯ 1. Yes\n   2. No\n")]
    [InlineData("│ Do you want to proceed?  │\n│ ❯ 1. Yes               │\n")]
    [InlineData("  Would you like to run the following command?\n\n› 1. Yes, proceed (y)\n  2. No\n")]
    public async Task Nothing_is_typed_while_the_agent_asks_to_pick_an_option(string screen)
    {
        var (host, log) = Recording(screen);

        Expect.Equal(CardReplySend.Asking, await host.SendReply(_session, "hello there", TestContext.Current.CancellationToken));
        Expect.True(!await host.SendLine(_session, "carry on", TestContext.Current.CancellationToken));
        Assert.Empty(Keys(log));
    }

    [Fact(Timeout = 30_000)]
    public async Task A_nudge_reaches_the_pane_of_a_real_tmux()
    {
        var read = Path.Combine(_tmux.Scratch, "read");
        Assert.NotNull(_tmux.Run("new-session", "-d", "-s", _session.Name, "read -r line; printf %s \"$line\" > '" + read + "'; sleep 60"));
        var host = new TmuxSessionHost(_tmux.Options, _clock);

        var send = host.SendLine(_session, "carry on;", TestContext.Current.CancellationToken).AsTask();
        await _clock.Paused();
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Expect.True(await send);
        for (var i = 0; i < 100 && !(File.Exists(read) && new FileInfo(read).Length > 0); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Expect.Equal("carry on;", await File.ReadAllTextAsync(read, TestContext.Current.CancellationToken));
    }

    [Fact(Timeout = 30_000)]
    public async Task A_nudge_is_typed_only_after_the_agent_reported_its_start()
    {
        var (host, log) = Recording();
        var files = new FakeLaunchFiles();
        files.Await(A.FirstLaunchId);
        var nudges = new TmuxSessionNudges(host, files);

        var early = nudges.Send(A.FirstLaunchId, "carry on", TestContext.Current.CancellationToken).AsTask();
        Assert.True(early.IsCompleted, "a line is on its way to an agent that has not reported its start");
        Assert.False(await early);
        Assert.False(File.Exists(log));
        files.Start(A.FirstLaunchId);
        var send = nudges.Send(A.FirstLaunchId, "carry on", TestContext.Current.CancellationToken).AsTask();
        await _clock.Paused();
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Assert.True(await send);
        Assert.Equal(2, Keys(log).Length);
    }

    private static string[] Keys(string log) => [.. File.ReadAllLines(log).Where(static l => l.Contains("send-keys", StringComparison.Ordinal))];

    private (TmuxSessionHost Host, string Log) Recording(string screen = "───\n› \n───\n", string? entered = null, char mark = '\u203A', string? typed = null)
    {
        var shown = Path.Combine(_tmux.Scratch, "screen");
        File.WriteAllText(shown, screen);
        var after = Path.Combine(_tmux.Scratch, "after");
        File.WriteAllText(after, entered ?? screen);
        var typedFile = Path.Combine(_tmux.Scratch, "typed");
        if (typed is not null)
        {
            File.WriteAllText(typedFile, typed);
        }

        var onType = typed is not null
            ? "cp '" + typedFile + "' '" + shown + "'"
            : "for last; do :; done; printf '\u2500\u2500\u2500\\n" + mark + " %s\\n\u2500\u2500\u2500\\n' \"$last\" > '" + shown + "'";
        var log = Path.Combine(_tmux.Scratch, "calls");
        var script = Path.Combine(_tmux.Scratch, "fake-tmux");
        _ = ExecutableScript.Write(script, "printf '%s\\n' \"$*\" >> '" + log + "'\ncase \" $* \" in *\" display-message \"*) echo '0 0';; *\" capture-pane \"*) cat '" + shown + "';; "
            + "*\" -l \"*) " + onType + ";; *\" Enter \"*) cp '" + after + "' '" + shown + "';; esac\n");
        return (new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch"), _clock), log);
    }

    private sealed class PauseClock : FakeTimeProvider, IDisposable
    {
        private readonly SemaphoreSlim _pauses = new(0);

        public void Dispose() => _pauses.Dispose();

        public Task Paused() => _pauses.WaitAsync(TestContext.Current.CancellationToken);

        public Task<bool> PausedWithin(TimeSpan limit) => _pauses.WaitAsync(limit, TestContext.Current.CancellationToken);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            if (dueTime == TimeSpan.FromMilliseconds(500))   // the pause between the text and its Enter: a call's time limit is a timer too
            {
                _ = _pauses.Release();
            }
            return timer;
        }
    }
}
