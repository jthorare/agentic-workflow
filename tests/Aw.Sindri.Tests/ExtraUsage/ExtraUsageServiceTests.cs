using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Features.ExtraUsage;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Billing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ExtraUsage;

/// <summary>The daily cap's services (issue 5696): a refusal asks the owner once, and each answer does what it says.</summary>
[Lane(TestLane.Unit)]
public sealed class ExtraUsageServiceTests
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("cap-test");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, revision: 1, occurrence: 1);
    private static readonly NodeId _node = NodeId.From("agent");
    private static readonly LaunchId _launch = NodeRunAddress.Of(_run, _node).Launch();

    private readonly SessionsRig _r = new();
    private readonly FakeExtraUsageStore _store = new();
    private readonly InMemoryWorkflowStore _workflows = new(TimeProvider.System);
    private readonly InMemoryWorkflowRunStore _runs = new(TimeProvider.System);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ExtraUsageLog Log => new(_r.Base.Held, _r.Base.Store, _r.Base.Events);

    private ExtraUsageRows Rows => new(_r.Snapshot,
        new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber(), _r.Files), new SessionPicks(_r.LaunchViews, _r.Files, _runs, _workflows));

    private RecordCapRefusalService Refusal => new(_store, Log, _r.Base.Clock);

    private ListExtraUsageService List => new(_store, _r.Files, Rows, _r.Base.Callers, _r.Base.Clock);

    private DecideExtraUsageService Decision => new(_store, _r.Files, Rows, Log, _r.Base.Callers, _r.Base.Clock);

    private IReadOnlyList<string> Recorded => [.. _r.Base.Store.Events.Select(static e => e.Envelope.Type).Where(static t => t.StartsWith("quota.", StringComparison.Ordinal))];

    // A step's session that ran into the cap.
    private async Task AtTheCap(string type = "run_agent")
    {
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var start = NodeId.From("start");
        var spec = new GraphSpec(Version: 1, "Cap test", Description: null, "unlimited", Resources: null,
            [new GraphNode(start, "manual", Title: null, [], OnFailure: null), new GraphNode(_node, type, Title: null, [], OnFailure: null)],
            [new GraphEdge(start, Output: null, _node)]);
        _ = (await _workflows.Create(id, _slug, spec, "owner", Token)).Value;
        _ = (await _runs.Insert(new WorkflowRun(_run, id, Revision: 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null,
            DateTimeOffset.UnixEpoch, EndedAt: null), Token)).Value;
        await _r.Launches.Item(repo: null);
        await _r.Launches.Start(_launch, run: _run.Value, node: _node.Value);
        _r.Files.Open(_launch);
        _ = _r.Publish([SessionsRig.Claude() with { LaunchId = _launch }]);
        _ = await _r.Base.HoldLease();
        Assert.True((await Refusal.Handle(new RecordCapRefusalRequest(_launch, 420_000), Token)).IsSuccess);
    }

    [Fact]
    public async Task An_agents_retries_ask_the_owner_once()
    {
        await AtTheCap();
        _r.Base.Clock.Advance(TimeSpan.FromSeconds(30));

        _ = await Refusal.Handle(new RecordCapRefusalRequest(_launch, 420_000), Token);

        Assert.Equal([EventTypes.QuotaAlert], Recorded);
    }

    [Fact]
    public async Task The_owner_reads_the_waiting_agent_by_its_name()
    {
        await AtTheCap();
        using var human = _r.Human();

        var row = Assert.Single((await List.Handle(new ListExtraUsageRequest(), Token)).Value.Asks);

        Assert.Equal((_launch, SessionsRig.Claude().Ref.ToString(), ExtraUsageState.Asking, 420_000L, null), (row.LaunchId, row.Session, row.State, row.NeededMicroUsd, row.FallbackLockedBy));
        Assert.Contains("cap-test", row.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ended_agent_waits_for_nobody()
    {
        await AtTheCap();
        _r.Files.Forget(_launch);
        using var human = _r.Human();

        Assert.Empty((await List.Handle(new ListExtraUsageRequest(), Token)).Value.Asks);
        Assert.Equal(SindriErrors.ExtraUsageUnknown.Code, (await Decision.Handle(new(_launch, ExtraUsageAction.Approve), Token)).Error.Code);
    }

    [Fact]
    public async Task A_paused_agent_can_still_be_allowed_one_request()
    {
        await AtTheCap();
        using var human = _r.Human();

        Assert.Equal(ExtraUsageState.Paused, (await Decision.Handle(new(_launch, ExtraUsageAction.Pause), Token)).Value.State);
        var approved = await Decision.Handle(new(_launch, ExtraUsageAction.Approve, 500_000), Token);

        Assert.Equal((ExtraUsageState.Approved, 500_000L), (approved.Value.State, approved.Value.MaxMicroUsd));
    }

    [Fact]
    public async Task A_fallback_asks_for_the_switch_and_a_pause_takes_it_back()
    {
        await AtTheCap();
        using var human = _r.Human();

        Assert.Equal(ExtraUsageState.Fallback, (await Decision.Handle(new(_launch, ExtraUsageAction.Fallback), Token)).Value.State);
        Assert.True(_r.Files.SwitchRequested(_launch));
        _ = await Decision.Handle(new(_launch, ExtraUsageAction.Pause), Token);

        Assert.False(_r.Files.SwitchRequested(_launch));
    }

    [Fact]
    public async Task A_pause_keeps_a_switch_to_an_agent_the_owner_picked()
    {
        await AtTheCap();
        using var human = _r.Human();
        _ = _r.Files.RequestSwitch(_launch, new SwitchPick("codex", "gpt-5"));

        _ = await Decision.Handle(new(_launch, ExtraUsageAction.Pause), Token);

        Assert.True(_r.Files.SwitchRequested(_launch));
    }

    [Fact]
    public async Task A_step_that_cant_switch_refuses_the_fallback_and_keeps_asking()
    {
        await AtTheCap("run_skill");
        using var human = _r.Human();

        var refused = await Decision.Handle(new(_launch, ExtraUsageAction.Fallback), Token);

        Assert.Equal((SindriErrors.ModelPickLocked.Code, SessionPicks.SkillStep), (refused.Error.Code, refused.Error.Message));
        Assert.Equal(ExtraUsageState.Asking, Assert.Single((await List.Handle(new ListExtraUsageRequest(), Token)).Value.Asks).State);
    }

    [Fact]
    public async Task Only_the_owner_answers()
    {
        await AtTheCap();
        using (_r.SessionOf("api"))
        {
            Assert.Equal(SindriErrors.AuthRefused.Code, (await Decision.Handle(new(_launch, ExtraUsageAction.Approve), Token)).Error.Code);
            Assert.Equal(SindriErrors.AuthRefused.Code, (await List.Handle(new ListExtraUsageRequest(), Token)).Error.Code);
        }

        using var human = _r.Human();
        _ = await Decision.Handle(new(_launch, ExtraUsageAction.Approve), Token);

        Assert.Equal([EventTypes.QuotaAlert, EventTypes.QuotaDecision], Recorded);
    }
}
