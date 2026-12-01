using Aw.Kernel;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.GetStatus;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// A source read that ran past its share of the pass is slow, not broken (#4603): its row is listed and the health stays healthy. The smoke's status read
/// 'health degraded' once on a loaded box because the team's tmux server took longer than the 100 ms the pass gives tmux. Time is the harness's fake clock.
/// </summary>
public sealed class CollectorLateSourceTests
{
    private const string Socket = "/tmp/tmux-1000/t1";
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    [Fact, Trait("Lane", "unit")]
    public async Task A_tmux_read_that_runs_late_is_listed_and_is_no_health_problem()
    {
        using var tmux = new BlockingTmuxServers();
        var table = new FakeProcessTable();
        var hosts = new SessionHosts(table, new FakeUnixSockets(), tmux, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles());
        var c = new CollectorHarness(processes: table, hosts: hosts);
        _ = table.With(Proc(400, 1, "tmux: server", ticks: 90))
            .With(Proc(410, 400, "claude", argv0: "claude"), SessionHostData.Env(("TMUX", Socket + ",400,0")), cwd: "/w/api");

        var pass = c.Pass(_budget);
        await tmux.Reads.Reached(1);
        c.Base.Clock.Advance(_budget);   // the read is still running when tmux's share of the pass ends
        _ = await pass;
        tmux.Release();

        var problems = c.Snapshot.Current!.Problems;
        var row = Assert.Single(problems);
        Assert.Equal(("tmux", "SND-SESSION-001"), (row.Source, row.Code));
        Assert.Empty(SessionHealth.Problems(problems));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tmux_read_that_throws_is_still_a_health_problem()
    {
        var table = new FakeProcessTable();
        var hosts = new SessionHosts(table, new FakeUnixSockets(), new ThrowingTmuxServers(), new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles());
        var c = new CollectorHarness(processes: table, hosts: hosts);
        _ = table.With(Proc(400, 1, "tmux: server", ticks: 90))
            .With(Proc(410, 400, "claude", argv0: "claude"), SessionHostData.Env(("TMUX", Socket + ",400,0")), cwd: "/w/api");

        _ = await c.Pass(_budget);

        var health = Assert.Single(SessionHealth.Problems(c.Snapshot.Current!.Problems));
        Assert.Equal(("SND-SESSION-001", "The tmux source couldn't be read in the last pass"), (health.Code, health.Text));
    }

    /// <summary>A tmux whose read throws: a broken source, not a slow one.</summary>
    private sealed class ThrowingTmuxServers : ITmuxServers
    {
        public Result<TmuxServerView> Read(string socket, CancellationToken cancellationToken) => throw new InvalidOperationException("broken");
    }
}
