using System.Globalization;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features;
using Aw.Sindri.Features.Jobs;
using Aw.Sindri.Features.StopProcess;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.RestartProcess;

/// <summary>
/// The open set (first-run spec decision 11, A4): a superset of scripts/lib/sindri-open-runs.sh. Its bash cases (a session with a launch counts, one
/// without does not), plus a workflow run with no agent session (running or waiting) and a running job that is not a code index one; queued and ended runs and ended jobs are not open.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class OpenRunsReadTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemorySessionSnapshot _snapshot = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly InMemoryJobViews _jobs = new();
    private readonly RebuildGate _rebuilds;

    public OpenRunsReadTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _rebuilds = new RebuildGate(_clock, static () => false);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly ViewsHarness _v = new();

    private OpenRunsRead Read => new(_snapshot, _workflows, _runs, _jobs, _rebuilds, new SessionsToEnd(_v.Views, _v.Slice.Profiles, new LaunchLiveness()));

    [Fact]
    public async Task Nothing_open_is_an_empty_set()
    {
        var open = await Read.Read(Token);

        Assert.True(open.IsSuccess);
        Assert.Empty(open.Value);
    }

    [Fact]
    public async Task A_launched_session_is_open_and_one_the_owner_started_is_not()
    {
        _snapshot.Publish(new SessionSnapshot([Session("aaaaaaaa-0000-4000-8000-000000000001", launched: true), Session("aaaaaaaa-0000-4000-8000-000000000002", launched: false)], [], [], KnownInstants.Epoch));

        var open = (await Read.Read(Token)).Value;

        var only = Assert.Single(open);
        // no launch row names it, so nobody knows whether a stop keeps it: it holds a restart
        Assert.Equal(("session", "claude-code/aaaaaaaa-0000-4000-8000-000000000001", "Fix login (an agent session; it ends with a stop: Sindri can't tell whether it runs in a sandbox)"), (only.Kind, only.Ref, only.Name));
        Assert.Equal("sindri://session/claude-code/aaaaaaaa-0000-4000-8000-000000000001", only.Link);
    }

    [Fact]
    public async Task A_session_that_a_stop_keeps_is_not_open()
    {
        await _v.Start(A.FirstLaunchId);   // live, no sandbox: 'sindri stop' leaves it running (issue 6025)
        _snapshot.Publish(new SessionSnapshot([Session("aaaaaaaa-0000-4000-8000-000000000001", launched: true)], [], [], KnownInstants.Epoch));

        var open = (await Read.Read(Token)).Value;

        Assert.Empty(open);
    }

    [Fact]
    public async Task A_sandboxed_session_is_open_and_says_that_a_stop_ends_it()
    {
        await _v.Start(A.FirstLaunchId, sandbox: Sandbox);
        _snapshot.Publish(new SessionSnapshot([Session("aaaaaaaa-0000-4000-8000-000000000001", launched: true)], [], [], KnownInstants.Epoch));

        var open = (await Read.Read(Token)).Value;

        Assert.Equal("Fix login (an agent session; it ends with a stop: it runs in a sandbox)", Assert.Single(open).Name);
    }

    [Fact]
    public async Task With_keepOnStop_false_every_session_is_open()
    {
        await _v.Start(A.FirstLaunchId);
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Launch: new LaunchSettings(KeepOnStop: false))).Value;
        _ = await _v.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
        _snapshot.Publish(new SessionSnapshot([Session("aaaaaaaa-0000-4000-8000-000000000001", launched: true)], [], [], KnownInstants.Epoch));

        var open = (await Read.Read(Token)).Value;

        Assert.Equal("Fix login (an agent session; it ends with a stop: launch.keepOnStop is false)", Assert.Single(open).Name);
    }

    private static SandboxSummary Sandbox => new(SandboxMechanism.Bubblewrap, "9f2c0a41d8e6", ["/work"], ["model"], NetworkMode.Enforce, InnerState.On, new SandboxLimitsSummary("12GiB", "400%", 2048),
        new SandboxCredentialsSummary(GithubCredentials.None), ModelLoginSource.OwnerCopy);

    [Fact]
    public async Task Running_and_waiting_workflow_runs_are_open_and_queued_or_ended_ones_are_not()
    {
        var workflow = await Workflow("nightly-gate", "Nightly gate");
        await Run(workflow, "nightly-gate", 14, WorkflowRunStatus.Running);
        await Run(workflow, "nightly-gate", 15, WorkflowRunStatus.Waiting);
        await Run(workflow, "nightly-gate", 16, WorkflowRunStatus.Queued);
        await Run(workflow, "nightly-gate", 13, WorkflowRunStatus.Succeeded);

        var open = (await Read.Read(Token)).Value;

        Assert.Equal(["Nightly gate (run 14, running)", "Nightly gate (run 15, waiting)"], [.. open.Select(static r => r.Name)], StringComparer.Ordinal);
        Assert.All(open, static r => Assert.Equal("workflow-run", r.Kind));
        Assert.Equal("sindri://workflow/nightly-gate/runs/nightly-gate%401%3A14", open[0].Link);
    }

    [Fact]
    public async Task A_running_job_is_open_and_an_ended_one_is_not()
    {
        _jobs.Put(A.Job().WithId(JobId.From("JOB-00000000000000000000000000000001")).OfKind(JobKind.From("RefreshContextMap"), JobKey.From("map")).InRepo(RepoName.From("agentic-workflow")).Build());
        _jobs.Put(A.Job().WithId(JobId.From("JOB-00000000000000000000000000000002")).Ended(JobState.Succeeded).Build());

        var open = (await Read.Read(Token)).Value;

        var only = Assert.Single(open);
        Assert.Equal(("job", "RefreshContextMap of agentic-workflow (a job)", "sindri://job/JOB-00000000000000000000000000000001"), (only.Kind, only.Name, only.Link));
    }

    [Theory]
    [InlineData("BuildCodeIndex")]
    [InlineData("EmbedCodeIndex")]
    public async Task A_code_index_job_goes_on_after_a_restart_so_it_is_not_open_gh5680(string kind)
    {
        _jobs.Put(A.Job().OfKind(JobKind.From(kind), JobKey.From("index:web")).InRepo(RepoName.From("web")).Build());

        Assert.Empty((await Read.Read(Token)).Value);
    }

    [Theory]
    [InlineData("EmbedCodeIndex")]
    [InlineData("BuildCodeIndex")]
    public async Task A_concept_scan_that_only_waits_for_a_code_index_job_is_not_open_gh6321(string holder)
    {
        var scan = JobId.From("JOB-00000000000000000000000000000003");
        _jobs.Put(A.Job().WithId(scan).OfKind(JobKind.From("ScanContextConcepts"), JobKey.From("concept-scan")).Build());
        var turn = await _rebuilds.Enter(JobKind.From(holder), JobId.From("JOB-00000000000000000000000000000004"), automatic: false, static _ => { }, Token);
        var waiting = _rebuilds.Enter(JobKind.From("ScanContextConcepts"), scan, automatic: true, static _ => { }, Token).AsTask();

        Assert.Empty((await Read.Read(Token)).Value);

        turn!.Dispose();
        using var held = await waiting.WaitAsync(Token);
        _ = Assert.Single((await Read.Read(Token)).Value);   // it has the turn now: it is at work, so a restart waits for it
    }

    // why: nothing starts a map build again after a restart for sure (a person asked for it), so it keeps the restart waiting even while it waits its turn
    [Fact]
    public async Task A_map_build_that_waits_for_the_embedding_is_still_open_gh6321()
    {
        var build = JobId.From("JOB-00000000000000000000000000000003");
        _jobs.Put(A.Job().WithId(build).OfKind(JobKind.From("BuildContextMap"), JobKey.From("map")).Build());
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var turn = await _rebuilds.Enter(JobKind.From("EmbedCodeIndex"), JobId.From("JOB-00000000000000000000000000000004"), automatic: false, static _ => { }, Token);
        var waiting = _rebuilds.Enter(JobKind.From("BuildContextMap"), build, automatic: false, static _ => { }, stop.Token).AsTask();

        _ = Assert.Single((await Read.Read(Token)).Value);

        await stop.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task The_set_lists_sessions_then_workflow_runs_then_jobs()
    {
        _snapshot.Publish(new SessionSnapshot([Session("aaaaaaaa-0000-4000-8000-000000000001", launched: true)], [], [], KnownInstants.Epoch));
        await Run(await Workflow("weekday-check", "Weekday check"), "weekday-check", 7, WorkflowRunStatus.Running);
        _jobs.Put(A.Job().Build());

        var open = (await Read.Read(Token)).Value;

        Assert.Equal(["session", "workflow-run", "job"], [.. open.Select(static r => r.Kind)], StringComparer.Ordinal);
    }

    private static ObservedSession Session(string id, bool launched) =>
        new(new SessionRef(AgentId.From("claude-code"), SessionId.From(id)), 1, 1, SessionState.Running, StateSource.Record, KnownInstants.Epoch)
        {
            LaunchId = launched ? A.FirstLaunchId : null,
            Title = "Fix login",
        };

    private async Task<WorkflowId> Workflow(string slug, string name)
    {
        var id = WorkflowId.From("WF-" + slug.Length.ToString("D32", CultureInfo.InvariantCulture));
        var spec = new GraphSpec(Version: 1, name, Description: null, Concurrency: null, Resources: null, Nodes: [new GraphNode(NodeId.From("start"), "manual", Title: null, [])], Edges: []);
        _ = (await _workflows.Create(id, WorkflowSlug.From(slug), spec, "owner", Token)).Value;
        return id;
    }

    private async Task Run(WorkflowId workflow, string slug, int occurrence, WorkflowRunStatus status)
    {
        var id = WorkflowRunId.From(string.Create(CultureInfo.InvariantCulture, $"{slug}@1:{occurrence}"));
        var ended = status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled;
        _ = (await _runs.Insert(new WorkflowRun(id, workflow, 1, """{"kind":"manual"}""", status, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch.AddMinutes(occurrence),
            ended ? KnownInstants.Epoch.AddMinutes(occurrence + 1) : null), Token)).Value;
    }
}
