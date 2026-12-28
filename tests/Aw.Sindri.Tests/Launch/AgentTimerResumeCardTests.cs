using System.Text.Json.Nodes;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Temporalio.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A session a timer wakes again is a new launch, so its card links it, after the card's lock is free (issue 6294).</summary>
[Trait("Lane", "integration")]
public sealed class AgentTimerResumeCardTests : IDisposable
{
    private readonly TempHome _home = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task A_woken_session_is_linked_on_the_card_once_the_lock_is_released()
    {
        var slice = new SliceHarness();
        _ = await slice.HoldLease();
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var slug = WorkflowSlug.From("timer-test");
        var agent = new GraphNode(NodeId.From("agent"), "run_agent", Title: null, new JsonObject { ["repo"] = "web", ["prompt"] = "Watch CI" }, OnFailure: null);
        var spec = new GraphSpec(Version: 1, "Timer test", Description: null, "unlimited", Resources: null, [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), agent], [new GraphEdge(NodeId.From("start"), Output: null, agent.Id)]);
        _ = (await workflows.Create(id, slug, spec, "owner", Token)).Value;
        var runId = WorkflowRunId.Of(slug, revision: 1, occurrence: 1);
        _ = (await runs.Insert(new WorkflowRun(runId, id, Revision: 1, """{"kind":"manual","payload":{"cardId":"crd_one"}}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, slice.Clock.GetUtcNow(), EndedAt: null), Token)).Value;
        using var database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), slice.Clock);
        var timers = new SqliteWorkflowTimers(database, slice.Clock);
        var first = NodeRunAddress.Of(runId, agent.Id).Launch();
        var timer = (await timers.Add(new WorkflowTimer { Id = WorkflowTimerId.From("tmr_1"), Run = runId, Node = agent.Id, ItemIndex = 0, Key = "k", Note = "check CI", FireAt = slice.Clock.GetUtcNow(), State = WorkflowTimer.Fired, Launch = first, ArmedBy = "owner" }, Token)).Value;
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("claude-code"))));
        var launcher = new FakeLauncher();
        var recorder = new AgentLaunchRecorder(slice.Store, slice.Held, slice.Events, new LaunchLiveness(), slice.Clock);
        var gate = new Gate();
        var links = new Links(gate);
        var ended = new Ended(first);
        var launching = new AgentNodeLaunching(
            new AgentNodeReading(runs, workflows, new GraphModelPortAdapter(new FakeModelPort())),
            new GraphResourceEnsurer(provisioner: null, workflows),
            new StepAgents(new Approved(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml"))),
            new AgentLaunchStart(
                new AgentLaunchWaiting(launcher, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder),
                recorder, new FakeRunDiff(), new AgentLaunchEnded(ended, new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), slice.Store)),
            launcher: launcher,
            cards: links);
        var activities = new AgentTimerActivities(timers, runs, launching, null!, ended, null!, gate);

        var resumed = await new ActivityEnvironment().RunAsync(() => activities.ResumeAsync(new AgentNodeRef(runId, agent.Id, ItemIndex: 0), timer.Id.Value, first.Value));

        var linked = Assert.Single(links.Starts);
        Assert.Equal(resumed.Launch, linked.Launch.Value);
        Assert.False(links.WasLocked);
    }

    [Fact]
    public async Task A_timer_that_wakes_a_step_waits_while_the_card_is_taken_and_starts_nothing()
    {
        var slice = new SliceHarness();
        _ = await slice.HoldLease();
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var slug = WorkflowSlug.From("timer-test");
        var agent = new GraphNode(NodeId.From("agent"), "run_agent", Title: null, new JsonObject { ["repo"] = "web", ["prompt"] = "Watch CI" }, OnFailure: null);
        var spec = new GraphSpec(Version: 1, "Timer test", Description: null, "unlimited", Resources: null, [new GraphNode(NodeId.From("start"), "manual", Title: null, [], OnFailure: null), agent], [new GraphEdge(NodeId.From("start"), Output: null, agent.Id)]);
        _ = (await workflows.Create(id, slug, spec, "owner", Token)).Value;
        var runId = WorkflowRunId.Of(slug, revision: 1, occurrence: 1);
        _ = (await runs.Insert(new WorkflowRun(runId, id, Revision: 1, """{"kind":"manual","payload":{"cardId":"crd_one"}}""", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, slice.Clock.GetUtcNow(), EndedAt: null), Token)).Value;
        using var database = new LedgerDatabase(new SindriSettings(_home.Path, Path.Combine(_home.Path, "profile.yaml")), slice.Clock);
        var timers = new SqliteWorkflowTimers(database, slice.Clock);
        var first = NodeRunAddress.Of(runId, agent.Id).Launch();
        var timer = (await timers.Add(new WorkflowTimer { Id = WorkflowTimerId.From("tmr_1"), Run = runId, Node = agent.Id, ItemIndex = 0, Key = "k", Note = "check CI", FireAt = slice.Clock.GetUtcNow(), State = WorkflowTimer.Fired, Launch = first, ArmedBy = "owner" }, Token)).Value;
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("web", "/work/web")], Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("claude-code"))));
        var launcher = new FakeLauncher();
        var recorder = new AgentLaunchRecorder(slice.Store, slice.Held, slice.Events, new LaunchLiveness(), slice.Clock);
        var gate = new Gate();
        var links = new Links(gate);
        var ended = new Ended(first);
        var launching = new AgentNodeLaunching(
            new AgentNodeReading(runs, workflows, new GraphModelPortAdapter(new FakeModelPort())),
            new GraphResourceEnsurer(provisioner: null, workflows),
            new StepAgents(new Approved(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml"))),
            new AgentLaunchStart(
                new AgentLaunchWaiting(launcher, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder, new Taken()),
                recorder, new FakeRunDiff(), new AgentLaunchEnded(ended, new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), slice.Store)),
            launcher: launcher,
            cards: links);
        var activities = new AgentTimerActivities(timers, runs, launching, null!, ended, null!, gate);

        var resumed = await new ActivityEnvironment().RunAsync(() => activities.ResumeAsync(new AgentNodeRef(runId, agent.Id, ItemIndex: 0), timer.Id.Value, first.Value));

        Assert.Equal(CardWaits.Turn, resumed.Launched.Launched.WaitText);
        Assert.Empty(launcher.Requests);
        Assert.Equal(WorkflowTimer.Fired, (await timers.Get(timer.Id, Token)).Value!.State);
    }

    // the card is taken: only the claim that does not take the card's lock is answered
    private sealed class Taken : ICardStepSeat
    {
        public ValueTask<Result<string?>> Claim(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<string?>> ClaimHeld(WorkflowRunId run, LaunchId step, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<string?>(CardWaits.Turn));

        public void Release(LaunchId step)
        {
        }
    }

    private sealed class Gate : ICardAutomationGate
    {
        public bool Held { get; private set; }

        public async ValueTask<Result<T>> Automated<T>(BoardCardId card, Func<BoardCardRow, CancellationToken, ValueTask<Result<T>>> act, CancellationToken cancellationToken)
        {
            Held = true;
            try
            {
                return await act(null!, cancellationToken);   // why: the timer's work reads no card row
            }
            finally
            {
                Held = false;
            }
        }

        public ValueTask<Result<T>> Owner<T>(BoardCardId card, Func<CancellationToken, ValueTask<Result<T>>> write, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class Links(Gate gate) : ICardAgentLinks
    {
        public List<CardAgentStart> Starts { get; } = [];

        public bool WasLocked { get; private set; }

        public ValueTask Link(WorkflowRun run, CardAgentStart start, CancellationToken cancellationToken)
        {
            Starts.Add(start);
            WasLocked = gate.Held;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }

    // the first launch, ended, with the session id a resume needs; no other launch is known
    private sealed class Ended(LaunchId first) : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(launch == first
            ? new LaunchRow(
                first, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "engine", LaunchState.Started,
                KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: SessionId.From("ses-1"), ReportedSessionId: null,
                TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null,
                new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch), new LaunchStep(), Sequence: 1)
            : null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
