using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.PickSessionModel;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.StartSession;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.PickSessionModel;

/// <summary>
/// POST and DELETE /sindri/sessions/{provider}/{id}/model-pick (issue 5696): a pick waits for the turn's end, the owner alone makes it, and
/// a session that can't switch says why.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class PickSessionModelTests
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("pick-test");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, revision: 1, occurrence: 1);
    private static readonly NodeId _node = NodeId.From("agent");
    private static readonly LaunchId _launch = NodeRunAddress.Of(_run, _node).Launch();

    private readonly SessionsRig _r = new();
    private readonly FakeStartChecks _checks = new();
    private readonly FakeModelCatalog _models = new FakeModelCatalog().With(AgentId.From("codex"), new ModelFacts("gpt-5", "GPT-5", ModelSource.Discovered));
    private readonly InMemoryWorkflowStore _workflows = new(TimeProvider.System);
    private readonly InMemoryWorkflowRunStore _runs = new(TimeProvider.System);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static SessionRef Session => SessionsRig.Claude().Ref;

    private SessionPicks Picks => new(_r.LaunchViews, _r.Files, _runs, _workflows);

    private PickSessionModelService Service => new(
        _r.Snapshot, Picks, _r.Files, new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Codex]), _checks, _models, _r.Base.Callers);

    private CancelModelPickService Cancel => new(_r.Snapshot, Picks, _r.Files, _r.Base.Callers);

    private static PickSessionModelRequest Codex(string? model = "gpt-5") => new(Session, AgentId.From("codex"), model);

    // A session of a workflow step, as the collector and the 'launches' view know it.
    private async Task Step(string type = "run_agent", LaunchId? launch = null)
    {
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var agent = new GraphNode(_node, type, Title: null, [], OnFailure: null);
        var spec = new GraphSpec(Version: 1, "Pick test", Description: null, "unlimited", Resources: null,
            [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), agent],
            [new GraphEdge(NodeId.From("start"), Output: null, agent.Id)]);
        _ = (await _workflows.Create(id, _slug, spec, "owner", Token)).Value;
        var run = new WorkflowRun(_run, id, Revision: 1, """{"kind":"manual"}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null,
            DateTimeOffset.UnixEpoch, EndedAt: null);
        _ = (await _runs.Insert(run, Token)).Value;
        await _r.Launches.Item(repo: null);
        await _r.Launches.Start(launch ?? _launch, run: _run.Value, node: _node.Value);
        _r.Files.Open(launch ?? _launch);
        _ = _r.Publish([SessionsRig.Claude() with { LaunchId = launch ?? _launch }]);
    }

    [Fact]
    public async Task A_pick_waits_in_the_launch_and_a_cancel_takes_it_back()
    {
        await Step();
        using var human = _r.Human();

        var picked = await Service.Handle(Codex(), Token);

        Assert.True(picked.IsSuccess, picked.IsError ? picked.Error.ToString() : null);
        Assert.Equal((new SwitchPick("codex", "gpt-5"), null), (picked.Value.Pending, picked.Value.LockedBy));
        Assert.Equal(new SwitchPick("codex", "gpt-5"), _r.Files.SwitchPicked(_launch));

        var kept = await Cancel.Handle(new CancelModelPickRequest(Session), Token);

        Assert.Null(kept.Value.Pending);
        Assert.False(_r.Files.SwitchRequested(_launch));
    }

    [Fact]
    public async Task Only_the_owner_picks_or_cancels()
    {
        await Step();
        using var agent = _r.SessionOf("api");

        Assert.Equal("SND-AUTH-002", (await Service.Handle(Codex(), Token)).Error.Code);
        Assert.Equal("SND-AUTH-002", (await Cancel.Handle(new CancelModelPickRequest(Session), Token)).Error.Code);
        Assert.False(_r.Files.SwitchRequested(_launch));
    }

    [Theory]
    [InlineData("gone", true, "SND-CLI-003")]
    [InlineData("gpt-5", false, "SND-AGENT-013")]
    public async Task An_agent_that_cannot_take_over_is_refused_while_the_first_one_still_works(string model, bool signedIn, string code)
    {
        await Step();
        _checks.SignedIn = signedIn;
        using var human = _r.Human();

        Assert.Equal(code, (await Service.Handle(Codex(model), Token)).Error.Code);
        Assert.False(_r.Files.SwitchRequested(_launch));
    }

    [Fact]
    public async Task A_step_a_person_holds_a_skill_step_and_a_session_outside_a_step_say_why_they_are_locked()
    {
        await Step("run_skill");
        using var human = _r.Human();
        Assert.Equal(SessionPicks.SkillStep, (await Picks.Of(_launch, Token)).LockedBy);

        _r.Files.MarkTakenOver(_launch, taken: true);
        Assert.Equal(SessionPicks.Held, (await Picks.Of(_launch, Token)).LockedBy);
        Assert.Equal("SND-MODEL-005", (await Service.Handle(Codex(), Token)).Error.Code);

        _ = _r.Publish([SessionsRig.Claude()]);
        Assert.Equal("SND-MODEL-005", (await Service.Handle(Codex(), Token)).Error.Code);
    }

    [Fact]
    public async Task A_run_that_switched_four_times_is_locked()
    {
        var address = NodeRunAddress.Of(_run, _node);
        await Step(launch: address.PivotLaunch(4));
        for (var i = 1; i < NodeRunAddress.MaxPivots; i++)
        {
            Assert.Null((await Picks.Of(address.PivotLaunch(4), Token)).LockedBy);
            await _r.Launches.Start(address.PivotLaunch(i), run: _run.Value, node: _node.Value);
        }

        Assert.Equal(SessionPicks.AtLimit, (await Picks.Of(address.PivotLaunch(4), Token)).LockedBy);
    }
}
