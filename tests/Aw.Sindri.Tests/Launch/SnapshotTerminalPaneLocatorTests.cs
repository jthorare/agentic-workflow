using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Mate;

namespace Aw.Sindri.Tests.Launch;

/// <summary>SnapshotTerminalPaneLocator resolves one-off sessions ('sindri-*') and workflow skill launches ('snd-*') onto the owned launch socket.</summary>
public sealed class SnapshotTerminalPaneLocatorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Owned_workflow_launch_session_resolves_to_the_launch_socket()
    {
        var locator = new SnapshotTerminalPaneLocator(new InMemorySessionSnapshot(), new TmuxHostOptions());
        var name = LaunchSessionName.For(A.FirstLaunchId);

        var found = await locator.Find(new SessionRef(AgentId.From("antigravity"), SessionId.From(name)), Token);

        Assert.True(found.IsSuccess, found.IsError ? found.Error.Message : null);
        Assert.Equal((TmuxHostOptions.DefaultSocket, false, name, name, false),
            (found.Value.Socket, found.Value.SocketIsPath, found.Value.Session, found.Value.Pane, found.Value.Foreign));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Invalid_snd_prefix_does_not_bypass_snapshot_lookup()
    {
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot([], [], [], KnownInstants.Epoch));
        var locator = new SnapshotTerminalPaneLocator(snapshot, new TmuxHostOptions());

        var found = await locator.Find(new SessionRef(AgentId.From("antigravity"), SessionId.From("snd-not-a-launch-id")), Token);

        Assert.True(found.IsError);
        Assert.Equal("SND-AGENT-016", found.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Before_the_first_scan_has_finished_a_session_is_not_said_to_be_gone()
    {
        var locator = new SnapshotTerminalPaneLocator(new InMemorySessionSnapshot(), new TmuxHostOptions());

        var found = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), Token);

        Assert.Equal("SND-AGENT-020", found.Match(static _ => string.Empty, static error => error.Code));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("tmux", "SND-SESSION-003", "SND-AGENT-020")]
    [InlineData("processes", "SND-SESSION-003", "SND-AGENT-020")]
    [InlineData("unix-sockets", "SND-SESSION-001", "SND-AGENT-020")]
    [InlineData("open-files", "SND-SESSION-001", "SND-AGENT-020")]
    [InlineData("collector", "SND-SESSION-002", "SND-AGENT-020")]
    [InlineData("fleet-states", "SND-SESSION-003", "SND-AGENT-016")]
    public async Task A_scan_that_could_not_look_does_not_prove_a_session_gone(string source, string problem, string expected)
    {
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot([], [], [new SessionProblem(source, problem, "it failed")], KnownInstants.Epoch));
        var locator = new SnapshotTerminalPaneLocator(snapshot, new TmuxHostOptions());

        var found = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), Token);

        Assert.Equal(expected, found.Match(static _ => string.Empty, static error => error.Code));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]   // tmux's own timeout and its skip window fail the read without a problem row
    public async Task A_listed_tmux_session_with_no_pane_is_not_said_to_have_none(bool noted)
    {
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot(
            [Observed("owners", new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1000/default", "default", Session: null, Pane: null) })],
            [], noted ? [new SessionProblem("tmux", "SND-SESSION-003", "it was late")] : [], KnownInstants.Epoch));
        var locator = new SnapshotTerminalPaneLocator(snapshot, new TmuxHostOptions());

        var found = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), Token);

        Assert.Equal("SND-AGENT-020", found.Match(static _ => string.Empty, static error => error.Code));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_launch_is_started_by_Sindri_and_a_session_the_owner_opened_is_not()
    {
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot(
        [
            Observed("owners", new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1000/default", "default", "work", "%1") }),
            Observed("launched", new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1000/" + TmuxHostOptions.DefaultSocket, "sindri", "snd-x", "%2") }),
            Observed("owners-rex", new HostInfo("rex", "rex") { RexBlock = "blk_1" }),
            Observed("launched-rex", new HostInfo("rex", "rex") { RexBlock = "blk_2" }) with { LaunchId = A.FirstLaunchId },
        ], [], [], KnownInstants.Epoch));
        var locator = new SnapshotTerminalPaneLocator(snapshot, new TmuxHostOptions());

        var started = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var id in (string[])[LaunchSessionName.For(A.FirstLaunchId), "owners", "launched", "owners-rex", "launched-rex"])
        {
            var found = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From(id)), Token);
            Assert.True(found.IsSuccess, found.IsError ? found.Error.Message : null);
            started[id] = found.Value.StartedBySindri;
        }

        Assert.Equal([true, false, true, false, true], started.Values);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_Mate_in_Rex_says_the_same_by_its_name_and_by_its_agents_session()
    {
        var rex = new FakeMateRexHost();
        var block = (await rex.Start("/mate", ["claude"], new Dictionary<string, string>(StringComparer.Ordinal), Token)).Value!;
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot([Observed("agents-own", new HostInfo("rex", "rex") { RexBlock = block.Block })], [], [], KnownInstants.Epoch));
        var locator = new SnapshotTerminalPaneLocator(snapshot, new TmuxHostOptions(), rex);

        var byName = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From(Core.Mate.MateSession.Name)), Token);
        var bySession = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("agents-own")), Token);

        Assert.Equal((true, true), (byName.Value.StartedBySindri, bySession.Value.StartedBySindri));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_target_names_the_server_that_has_the_pane()
    {
        var snapshot = new InMemorySessionSnapshot();
        snapshot.Publish(new SessionSnapshot(
            [Observed("owners", new HostInfo("tmux", "tmux") { Tmux = new TmuxFacts("/tmp/tmux-1000/default", "default", "work", "%0") { ServerPid = 400 } })],
            [], [], KnownInstants.Epoch));
        var locator = new SnapshotTerminalPaneLocator(snapshot, new TmuxHostOptions());

        var found = await locator.Find(new SessionRef(AgentId.From("claude-code"), SessionId.From("owners")), Token);

        Assert.Equal(400, found.Value?.ServerPid);
    }

    private static ObservedSession Observed(string id, HostInfo host) =>
        new(new SessionRef(AgentId.From("claude-code"), SessionId.From(id)), 100, 1, SessionState.Idle, StateSource.Record, KnownInstants.Epoch) { Host = host };
}
