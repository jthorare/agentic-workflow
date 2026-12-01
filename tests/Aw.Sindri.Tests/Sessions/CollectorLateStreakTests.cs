using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.GetStatus;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// A source that is late on every pass is broken, not slow (#4649): from the third late pass in a row its row is a health problem that says since when.
/// One on-time read starts the count again; a pass that doesn't read the source leaves its count alone (#4735). The tmux read blocks until released; an
/// abandoned read keeps later passes late without a second read.
/// </summary>
public sealed class CollectorLateStreakTests
{
    private const string Socket = "/tmp/tmux-1000/t1";
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    [Fact, Trait("Lane", "unit")]
    public async Task Three_late_passes_in_a_row_make_the_late_row_a_health_problem_that_says_since_when()
    {
        var tmux = new SwitchTmux();
        var c = Harness(tmux);
        var counted = c.Now + _budget;   // the first late pass is counted when it ends, at tmux's deadline

        await LatePass(c, tmux);
        await LatePass(c, tmux);
        Assert.Empty(SessionHealth.Problems(c.Snapshot.Current!.Problems));
        await LatePass(c, tmux);

        var health = Assert.Single(SessionHealth.Problems(c.Snapshot.Current!.Problems));
        Assert.Equal("SND-SESSION-001", health.Code);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"The tmux source has been too slow since {counted.UtcDateTime:yyyy-MM-dd HH:mm:ss} UTC"), health.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pass_that_does_not_read_the_source_leaves_its_count_alone()
    {
        var tmux = new SwitchTmux();
        var table = new FakeProcessTable();
        var c = Harness(tmux, table);
        await LatePass(c, tmux);
        await LatePass(c, tmux);

        table.Exit(410);   // no session in tmux: this pass never reads the tmux source
        await OnTimePass(c, tmux);
        Assert.Equal(2, tmux.Reads.Count);
        _ = table.With(Agent(), SessionHostData.Env(("TMUX", Socket + ",400,0")), cwd: "/w/api");
        await LatePass(c, tmux);

        _ = Assert.Single(SessionHealth.Problems(c.Snapshot.Current!.Problems));   // two late passes before the gap and one after are three in a row
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_read_that_ignores_cancel_keeps_every_later_pass_late_without_a_second_read()
    {
        using var tmux = new DeafTmux();
        var c = Harness(tmux);
        var pass = c.Pass(_budget);
        await tmux.Reads.Reached(1);
        c.Base.Clock.Advance(_budget);
        _ = await pass;

        c.Base.Clock.Advance(TimeSpan.FromSeconds(2));
        _ = await c.Pass(_budget);   // the first read is still running: late at once, through the abandoned read
        c.Base.Clock.Advance(TimeSpan.FromSeconds(2));
        _ = await c.Pass(_budget);

        Assert.Equal(1, tmux.Reads.Count);
        Assert.Contains("has been too slow since", Assert.Single(SessionHealth.Problems(c.Snapshot.Current!.Problems)).Text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Two_late_passes_and_an_on_time_one_start_the_count_again()
    {
        var tmux = new SwitchTmux();
        var c = Harness(tmux);

        await LatePass(c, tmux);
        await LatePass(c, tmux);
        await OnTimePass(c, tmux);
        await LatePass(c, tmux);
        await LatePass(c, tmux);

        Assert.Empty(SessionHealth.Problems(c.Snapshot.Current!.Problems));
        Assert.Equal("SND-SESSION-001", Assert.Single(c.Snapshot.Current!.Problems).Code);   // still listed as late
    }

    [Fact, Trait("Lane", "unit")]
    public async Task One_on_time_pass_clears_the_health_problem()
    {
        var tmux = new SwitchTmux();
        var c = Harness(tmux);
        await LatePass(c, tmux);
        await LatePass(c, tmux);
        await LatePass(c, tmux);
        _ = Assert.Single(SessionHealth.Problems(c.Snapshot.Current!.Problems));

        await OnTimePass(c, tmux);

        Assert.Empty(c.Snapshot.Current!.Problems);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stuck_read_on_one_socket_does_not_make_another_socket_late()
    {
        using var tmux = new PerSocketTmux("/tmp/tmux-1000/a");
        var table = new FakeProcessTable();
        var hosts = new SessionHosts(table, new FakeUnixSockets(), tmux, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles());
        var c = new CollectorHarness(processes: table, hosts: hosts);
        _ = table.With(Proc(400, 1, "tmux: server", ticks: 90))
            .With(Proc(410, 400, "claude", argv0: "claude"), SessionHostData.Env(("TMUX", "/tmp/tmux-1000/a,400,0")), cwd: "/w/api")
            .With(Proc(420, 400, "claude", argv0: "claude"), SessionHostData.Env(("TMUX", "/tmp/tmux-1000/b,401,0")), cwd: "/w/web");
        var pass = c.Pass(_budget);
        await tmux.Stuck.Reached(1);
        c.Base.Clock.Advance(_budget / 5);   // socket A's share of the pass ends while its read ignores cancel
        _ = await pass;
        c.Base.Clock.Advance(TimeSpan.FromSeconds(2));

        _ = await c.Pass(_budget);   // A is still stuck: late at once. B has its own key and reads again.

        Assert.Equal(1, tmux.Stuck.Count);
        Assert.Equal(2, tmux.Answered.Count);
    }

    private static CollectorHarness Harness(ITmuxServers tmux, FakeProcessTable? processes = null)
    {
        var table = processes ?? new FakeProcessTable();
        var hosts = new SessionHosts(table, new FakeUnixSockets(), tmux, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles());
        var c = new CollectorHarness(processes: table, hosts: hosts);
        _ = table.With(Proc(400, 1, "tmux: server", ticks: 90))
            .With(Agent(), SessionHostData.Env(("TMUX", Socket + ",400,0")), cwd: "/w/api");
        return c;
    }

    private static ProcessEntry Agent() => Proc(410, 400, "claude", argv0: "claude");

    /// <summary>One pass in which the tmux read starts and runs past its share of the pass.</summary>
    private static async Task LatePass(CollectorHarness c, SwitchTmux tmux)
    {
        await c.Discovery.AbandonedSettled();   // the last late read was cancelled; a new read starts only once it is done
        tmux.Slow = true;
        var seen = tmux.Reads.Count;
        var pass = c.Pass(_budget);
        await tmux.Reads.Reached(seen + 1);
        c.Base.Clock.Advance(_budget);   // the read is still running when tmux's share of the pass ends
        _ = await pass;
        c.Base.Clock.Advance(TimeSpan.FromSeconds(2));
    }

    private static async Task OnTimePass(CollectorHarness c, SwitchTmux tmux)
    {
        tmux.Slow = false;
        await c.Discovery.AbandonedSettled();
        _ = await c.Pass(_budget);
        c.Base.Clock.Advance(TimeSpan.FromSeconds(2));
    }

    /// <summary>A tmux that blocks until its read is cancelled while <see cref="Slow"/>, and answers at once otherwise.</summary>
    private sealed class SwitchTmux : ITmuxServers
    {
        public ReadSignal Reads { get; } = new();

        public bool Slow { get; set; }

        public Result<TmuxServerView> Read(string socket, CancellationToken cancellationToken)
        {
            Reads.Increment();
            if (Slow)
            {
                _ = cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(10));
            }

            return SindriErrors.SessionSourceFailed.With("tmux");
        }
    }

    /// <summary>A tmux whose read ignores its token and blocks until the test ends (#4735): the abandoned read is never done while the passes run.</summary>
    private sealed class DeafTmux : ITmuxServers, IDisposable
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ReadSignal Reads { get; } = new();

        public Result<TmuxServerView> Read(string socket, CancellationToken cancellationToken)
        {
            Reads.Increment();
            _ = _released.Task.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
            return SindriErrors.SessionSourceFailed.With("tmux");
        }

        public void Dispose() => _released.TrySetResult();
    }

    /// <summary>A tmux whose read of one socket ignores its token and blocks until the test ends; any other socket answers at once.</summary>
    private sealed class PerSocketTmux(string stuckSocket) : ITmuxServers, IDisposable
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ReadSignal Stuck { get; } = new();

        public ReadSignal Answered { get; } = new();

        public Result<TmuxServerView> Read(string socket, CancellationToken cancellationToken)
        {
            if (!string.Equals(socket, stuckSocket, StringComparison.Ordinal))
            {
                Answered.Increment();
                return new TmuxServerView([], []);
            }

            Stuck.Increment();
            _ = _released.Task.Wait(TimeSpan.FromSeconds(30), CancellationToken.None);
            return SindriErrors.SessionSourceFailed.With("tmux");
        }

        public void Dispose() => _released.TrySetResult();
    }
}
