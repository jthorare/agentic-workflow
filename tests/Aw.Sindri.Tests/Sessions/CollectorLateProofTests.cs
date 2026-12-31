using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// What a late read of open files or sockets says about a session that the pass does not list. It blocks the proof that an agent is gone only when a session lost its
/// name for it: with more than 20 agents on a Mac that read is late in almost every pass, and no ended agent could be proven gone.
/// </summary>
public sealed class CollectorLateProofTests : IDisposable
{
    private const string Socket = "/tmp/tmux-501/sindri-launch";
    private const int Server = 400;
    private const int Agent = 410;
    private static readonly TimeSpan _budget = TimeSpan.FromSeconds(1);

    private readonly LateSources _sources = new();

    public void Dispose() => _sources.Dispose();

    private CollectorHarness Collector(string name, params (string, string)[] environment)
    {
        _sources.Sockets[7] = Socket;
        _ = _sources.Table.With(Proc(Server, 1, "tmux: server", ticks: 90), files: ["socket:[7]"])
            .With(Proc(Agent, Server, name, argv0: name), SessionHostData.Env(environment), "/w/api");
        _ = _sources.Tmux.With(Socket, new TmuxServerView([new TmuxPane(Agent, "snd-x", 0, 0, "%0")], []));
        return new CollectorHarness(
            processes: _sources,
            records: _sources,
            fleet: _sources,
            hosts: new SessionHosts(_sources, _sources, _sources, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles()));
    }

    private async Task<SessionProblem> LatePass(CollectorHarness c, string source, int? pid)
    {
        _sources.Stick(source, pid);
        var pass = c.Pass(_budget);
        await _sources.Stuck.Reached(1);
        c.Base.Clock.Advance(_budget);
        _ = await pass;
        _sources.Release();
        await c.Discovery.AbandonedSettled();
        var row = Assert.Single(c.Snapshot.Current!.Problems);
        Assert.Equal((source, SindriErrors.SessionSourceFailed.Code), (row.Source, row.Code));
        return row;
    }

    private static async Task<string> Asked(CollectorHarness c)
    {
        var locator = new SnapshotTerminalPaneLocator(c.Snapshot, new TmuxHostOptions());
        return (await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("ended")), TestContext.Current.CancellationToken)).Error.Code;
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("open-files", Agent)]   // Claude Code's id comes from its record or hook, never from its open files
    [InlineData("open-files", Server)]
    [InlineData("unix-sockets", null)]
    public async Task A_late_read_that_cost_no_session_its_name_leaves_an_ended_agent_proven_gone(string source, int? pid)
    {
        var c = Collector("claude", ("TMUX", Socket + ",400,0"));

        var row = await LatePass(c, source, pid);

        Assert.False(CardAgentProof.Hides(row));
        Assert.Equal(SindriErrors.AgentPaneGone.Code, await Asked(c));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("open-files", Agent, "codex", true)]   // the conversation it holds is only in its open files
    [InlineData("open-files", Server, "claude", false)]   // no TMUX either: nothing says which server it runs on
    [InlineData("unix-sockets", null, "claude", false)]
    public async Task A_late_read_that_cost_a_session_its_name_proves_nothing(string source, int? pid, string name, bool socketKnown)
    {
        var c = socketKnown ? Collector(name, ("TMUX", Socket + ",400,0")) : Collector(name);

        var row = await LatePass(c, source, pid);

        Assert.True(CardAgentProof.Hides(row));
        Assert.Equal(SindriErrors.AgentPaneUnknown.Code, await Asked(c));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_mark_stays_on_the_row_of_a_source_that_is_late_for_long()
    {
        var c = Collector("claude", ("TMUX", Socket + ",400,0"));
        _sources.OpeningFiles = pid => c.Base.Clock.Advance(pid == Agent ? _budget : TimeSpan.Zero);
        SessionProblem? row = null;
        for (var pass = 0; pass < SessionProblems.LateAfter; pass++)
        {
            _sources.Stick("open-files", Agent);
            _ = await c.Pass(_budget);
            _sources.Release();
            await c.Discovery.AbandonedSettled();
            row = Assert.Single(c.Snapshot.Current!.Problems);
        }

        Assert.Contains("has been too slow since", row!.Text, StringComparison.Ordinal);
        Assert.False(CardAgentProof.Hides(row));
    }
}
