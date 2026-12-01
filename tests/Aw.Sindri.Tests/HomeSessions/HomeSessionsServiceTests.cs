using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.HomeSessions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.HomeSessions;

/// <summary>
/// The 'home-sessions' collector (home spec §3.2 'agent-asking'): an asking session raises one row, a session that stops asking clears it, a session whose id is a
/// 'pid-...' stand-in makes none, and a lane's queued PRs hang off its row as 'item-of' edges when aw-meta can be read.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class HomeSessionsServiceTests
{
    private const string RepoDirectory = "/home/owner/repos/agentic-workflow";
    private const string Pane = "Do you want to delete /home/owner/secret.txt?";

    private readonly SliceHarness _h = new();
    private readonly InMemorySessionSnapshot _sessions = new();
    private readonly FakeMetaTeamReader _team = new(Box());
    private readonly FakeForgeRepos _repos = new FakeForgeRepos().Put(RepoDirectory, new PullRepo("github.com", "jthorare", "agentic-workflow"));
    private readonly InMemoryHomeView _view = new();
    private readonly HomeSessionsService _service;
    private LeaseGrant? _grant;
    private long _projected;

    public HomeSessionsServiceTests()
    {
        _service = new HomeSessionsService(_sessions, _team, _repos, _view, new HomeRowWriter(_h.Store, _h.Events), new PassThroughScrubber(), _h.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Asking_session_raises_one_agent_asking_row_and_clears_it_when_it_stops()
    {
        Publish(Session("claude-code", "sess-1", SessionState.Asking, lane: null, tool: "Bash"));

        var first = await Tick();
        var second = await Tick();

        var raised = Assert.Single(await Raised());
        Assert.Equal(("session:claude-code/sess-1", HomeKind.AgentAsking, "claude-code: asks to run Bash"), (raised.Row.Id.Value, raised.Row.Kind, raised.Row.Title));
        Assert.DoesNotContain(Pane, raised.Row.Title, StringComparison.Ordinal);
        Assert.False(first.Idle);
        Assert.True(second.Idle);

        Publish(Session("claude-code", "sess-1", SessionState.Running, lane: null, tool: null));
        _ = await Tick();

        Assert.Equal([EventTypes.HomeRowRaised, EventTypes.HomeRowCleared], [.. (await Events()).Select(static e => e.Envelope.Type)]);
        Assert.Null((await _view.Get(HomeRowId.From("session:claude-code/sess-1"), Token)).Value);
    }

    [Fact]
    public async Task Session_with_unknown_id_makes_no_row()
    {
        Publish(Session("claude-code", "pid-4242-99", SessionState.Asking, lane: null, tool: "Bash", idKnown: false));

        var pass = await Tick();

        Assert.True(pass.Idle);
        Assert.Empty(await Events());
    }

    [Fact]
    public async Task A_lane_session_has_an_item_of_edge_to_each_pr_its_lane_queued()
    {
        Publish(Session("claude-code", "sess-2", SessionState.Asking, lane: "qa", tool: "Edit"));

        _ = await Tick();

        var raised = Assert.Single(await Raised());
        Assert.Equal("qa: asks to run Edit", raised.Row.Title);
        Assert.Equal(
            [new HomeEdge("session:claude-code/sess-2", "gh:ready:jthorare/agentic-workflow#3099", HomeEdgeKind.ItemOf)],
            raised.Edges);
    }

    [Fact]
    public async Task Without_an_aw_meta_team_the_row_still_raises_with_no_edges()
    {
        _team.Team = MetaTeamRead.NotAvailable("aw-meta is not on the PATH");
        Publish(Session("claude-code", "sess-2", SessionState.Asking, lane: "qa", tool: "Edit"));

        var pass = await Tick();

        Assert.False(pass.Idle);
        Assert.Empty(Assert.Single(await Raised()).Edges);
    }

    private static MetaTeamRead Box() => new(
        200_000,
        [new MetaLane("qa", "sindri-v3-qa", "6f1c2a9e", 120_000, 200_000, "Ok")],
        [new MetaQueuedPr(3099, "sindri-v3-qa", "Pass", Github: null), new MetaQueuedPr(3101, "sindri-v3-api", "Pass", Github: null)],
        [],
        RepoDirectory,
        Unavailable: null);

    private static ObservedSession Session(string provider, string id, SessionState state, string? lane, string? tool, bool idKnown = true) =>
        new(new SessionRef(AgentId.From(provider), SessionId.From(id)), Pid: 1, StartTicks: 1, state, StateSource.Hook, KnownInstants.Epoch)
        {
            IdKnown = idKnown,
            Reason = state == SessionState.Asking ? AskingReason.Approval : null,
            Tool = tool,
            Lane = lane,
        };

    private void Publish(params ObservedSession[] sessions) => _sessions.Publish(new SessionSnapshot(sessions, [], [], _h.Clock.GetUtcNow()));

    private async Task<LeaseGrant> Grant() => _grant ??= await _h.HoldLease();

    // One pass a minute after the last, then the projector's fold of what it wrote.
    private async Task<ScheduledResult> Tick()
    {
        var grant = await Grant();
        _h.Clock.Advance(TimeSpan.FromMinutes(1));
        var result = await _service.Run(new ScheduledRun(grant, _h.Clock.GetUtcNow()), Token);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        foreach (var recorded in await Events(after: _projected))
        {
            Fold(recorded);
            _projected = recorded.Sequence;
        }

        return result.Value;
    }

    private void Fold(LedgerEvent recorded)
    {
        if (recorded.Envelope.Type == EventTypes.HomeRowRaised)
        {
            _view.Put(_h.Events.Payload<HomeRowRaised>(recorded).Value.Row);
        }
        else if (recorded.Envelope.Type == EventTypes.HomeRowCleared)
        {
            _view.Remove(_h.Events.Payload<HomeRowCleared>(recorded).Value.Id);
        }
    }

    private async Task<IReadOnlyList<HomeRowRaised>> Raised() =>
        [.. (await Events()).Where(static e => e.Envelope.Type == EventTypes.HomeRowRaised).Select(e => _h.Events.Payload<HomeRowRaised>(e).Value)];

    private async Task<IReadOnlyList<LedgerEvent>> Events(long after = 0) =>
        [.. (await _h.Store.ReadAfter(after, 1000, Token)).Value.Where(static e => e.Envelope.Type.StartsWith("home.", StringComparison.Ordinal))];
}
