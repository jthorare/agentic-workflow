using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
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

    public void Dispose() => _tmux.Dispose();

    [Fact]
    public async Task Enter_is_sent_only_after_the_pause()
    {
        var (host, log) = Recording();

        var send = host.SendReply(_session, "hello", CancellationToken.None).AsTask();
        await _clock.Paused.WaitAsync(TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMilliseconds(499));
        Expect.True(!send.IsCompleted && Keys(log).Length == 1);
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        Expect.Equal(CardReplySend.Sent, await send);
        Expect.True(Keys(log) is [var typed, var entered] && typed.EndsWith("-l -- hello", StringComparison.Ordinal) && entered.EndsWith(" Enter", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_reply_cancelled_in_the_pause_is_unknown()
    {
        var (host, log) = Recording();
        using var stop = new CancellationTokenSource();

        var send = host.SendReply(_session, "hello", stop.Token).AsTask();
        await _clock.Paused.WaitAsync(TestContext.Current.CancellationToken);
        await stop.CancelAsync();

        Expect.Equal(CardReplySend.Unknown, await send);
        _ = Assert.Single(Keys(log));
    }

    [Fact]
    public async Task A_nudge_due_while_a_reply_waits_for_its_Enter_types_nothing()
    {
        var (host, log) = Recording();
        var nudges = new TmuxSessionNudges(host);
        var launch = A.FirstLaunchId;

        var reply = new TmuxCardReplyTerminal(host).Send(launch, "hello", CancellationToken.None).AsTask();
        await _clock.Paused.WaitAsync(TestContext.Current.CancellationToken);
        var nudge = nudges.TrySend(launch, "carry on", CancellationToken.None).AsTask();
        while (!reply.IsCompleted || !nudge.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Expect.Equal((CardReplySend.Sent, NudgeSent.Busy), (await reply, await nudge));
        Expect.True(Keys(log) is [var typed, var entered] && typed.EndsWith("-l -- hello", StringComparison.Ordinal) && entered.EndsWith(" Enter", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_timer_line_due_during_a_reply_is_typed_after_the_reply_s_Enter()
    {
        var (host, log) = Recording();
        var launch = A.FirstLaunchId;

        var reply = new TmuxCardReplyTerminal(host).Send(launch, "hello", CancellationToken.None).AsTask();
        await _clock.Paused.WaitAsync(TestContext.Current.CancellationToken);
        var line = new TmuxSessionNudges(host).Send(launch, "timer", CancellationToken.None).AsTask();
        while (!reply.IsCompleted || !line.IsCompleted)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(500));
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Expect.True(await line);
        var keys = Keys(log);
        Expect.True(keys.Length == 4 && keys[1].EndsWith(" Enter", StringComparison.Ordinal) && keys[2].EndsWith("-l -- timer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_nudge_reaches_the_pane_of_a_real_tmux()
    {
        var read = Path.Combine(_tmux.Scratch, "read");
        Assert.NotNull(_tmux.Run("new-session", "-d", "-s", _session.Name, "read -r line; printf %s \"$line\" > '" + read + "'; sleep 60"));
        var host = new TmuxSessionHost(_tmux.Options, _clock);

        var send = host.SendLine(_session, "carry on;", CancellationToken.None).AsTask();
        await _clock.Paused.WaitAsync(TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromMilliseconds(500));

        Expect.True(await send);
        for (var i = 0; i < 100 && !(File.Exists(read) && new FileInfo(read).Length > 0); i++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Expect.Equal("carry on;", await File.ReadAllTextAsync(read, TestContext.Current.CancellationToken));
    }

    private static string[] Keys(string log) => [.. File.ReadAllLines(log).Where(static l => l.Contains("send-keys", StringComparison.Ordinal))];

    private (TmuxSessionHost Host, string Log) Recording()
    {
        var log = Path.Combine(_tmux.Scratch, "calls");
        var script = Path.Combine(_tmux.Scratch, "fake-tmux");
        _ = ExecutableScript.Write(script, "printf '%s\\n' \"$*\" >> '" + log + "'\ncase \" $* \" in *\" display-message \"*) echo '0 0';; esac\n");
        return (new TmuxSessionHost(new TmuxHostOptions(script, "sindri-launch"), _clock), log);
    }

    private sealed class PauseClock : FakeTimeProvider
    {
        private readonly TaskCompletionSource _paused = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Paused => _paused.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _ = _paused.TrySetResult();
            return timer;
        }
    }
}
