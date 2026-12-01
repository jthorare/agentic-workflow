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
/// One on-time read starts the count again. The tmux read blocks until released; an abandoned read keeps later passes late without a second read.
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

        await LatePass(c, tmux);
        await LatePass(c, tmux);
        Assert.Empty(SessionHealth.Problems(c.Snapshot.Current!.Problems));
        await LatePass(c, tmux);

        var health = Assert.Single(SessionHealth.Problems(c.Snapshot.Current!.Problems));
        Assert.Equal("SND-SESSION-001", health.Code);
        Assert.Contains("The tmux source has been too slow since", health.Text, StringComparison.Ordinal);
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

    private static CollectorHarness Harness(ITmuxServers tmux)
    {
        var table = new FakeProcessTable();
        var hosts = new SessionHosts(table, new FakeUnixSockets(), tmux, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles());
        var c = new CollectorHarness(processes: table, hosts: hosts);
        _ = table.With(Proc(400, 1, "tmux: server", ticks: 90))
            .With(Proc(410, 400, "claude", argv0: "claude"), SessionHostData.Env(("TMUX", Socket + ",400,0")), cwd: "/w/api");
        return c;
    }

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
}
