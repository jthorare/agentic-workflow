using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Testing.Engine;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>What brings a step's agent back is what started it: the same rules, folder, time limit and model (issue 6752).</summary>
[Trait("Lane", "integration")]
public sealed class AgentStepRebuildTests
{
    private const string Docs = "/work/docs";

    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly NodeId _agent = NodeId.From("agent");
    private static readonly SessionId _session = SessionId.From("5e55e55e-0000-4000-8000-000000000001");
    private static readonly LaunchId _next = LaunchId.From("LCH-" + new string('0', 31) + "9");

    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Config() => new()
    {
        ["repo"] = "web",
        ["prompt"] = "Watch CI",
        ["readOnlyRepos"] = new JsonArray("docs"),
        ["allowPush"] = false,
        ["timeout"] = "45m",
    };

    [Fact]
    public async Task A_persons_resume_has_the_settings_of_the_first_launch()
    {
        var (launching, node) = await Setup("run_agent", """{"kind":"manual"}""");
        _ = await launching.Launch(node, Token);
        var first = Assert.Single(_launcher.Requests);

        var again = await launching.Rebuild(Row(first.Launch, "claude-code"), _next, _session, Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        var request = again.Value;
        var (was, now) = (first.Step!.Policy!, request.Step!.Policy!);
        Assert.Equal(was.AllowedTools, now.AllowedTools);
        Assert.Equal(was.DeniedTools, now.DeniedTools);
        Assert.Equal(was.ReadOnlyPaths, now.ReadOnlyPaths);
        Assert.Equal([Docs], now.ReadOnlyPaths);
        Assert.Equal(was.WritablePath, now.WritablePath);
        Assert.Null(now.Github);
        Assert.True(now.ResumeHook);
        Assert.Equal(first.StepTimeout, request.StepTimeout);
        Assert.Equal(first.Task!.HostGroups, request.Task!.HostGroups);
        Assert.Equal(first.Worktree, request.Worktree);
        Assert.Equal(first.Node, request.Node);
        Assert.Equal((_next, LaunchMode.Resume, _session, "opus"), (request.Launch, request.Mode, request.Resume!.Value, request.Step.Model));
        Assert.True(request.ByPerson);
        Assert.False(request.Attended);
    }

    // why: a step that may only read and one that may not push come back by themselves, so what they start with is compared, not a flag
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task A_limited_step_starts_again_with_the_same_arguments_and_settings(bool readsOnly, bool pushes)
    {
        var config = Config();
        config["allowPush"] = pushes;
        if (!readsOnly)
        {
            _ = config.Remove("readOnlyRepos");
        }

        var (launching, node) = await Setup("run_agent", """{"kind":"manual"}""", config);
        _ = await launching.Launch(node, Token);
        var first = Assert.Single(_launcher.Requests);

        var again = await launching.Rebuild(Row(first.Launch, "claude-code"), _next, _session, Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal(readsOnly ? [Docs] : [], again.Value.Step!.Policy!.ReadOnlyPaths ?? []);
        var (was, now) = (await Started(first.Step! with { Model = "opus" }), await Started(again.Value.Step));   // the recorded launch names the model it ran on
        Assert.Equal(was.Arguments, now.Arguments);
        Assert.Equal(was.Permissions, now.Permissions);
        Assert.Equal((first.GithubPushApproved, first.Step!.Policy!.Github), (again.Value.GithubPushApproved, again.Value.Step.Policy.Github));
        Assert.Equal(pushes, again.Value.GithubPushApproved);
    }

    // what a terminal at this step's settings is started with: its model and mode, and the permissions of its settings file
    private static async Task<(string Arguments, string Permissions)> Started(StepArgs step)
    {
        using var home = new TempHome();
        var work = Directory.CreateDirectory(Path.Combine(home.Path, "work")).FullName;   // why: the settings of two starts are compared, so the work folder gets a parent no other test writes into
        var host = new FakeSessionHost();
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => host, new FakeTerminalViewer(), new LauncherOptions(home.Path) { SindriHome = home.Path }, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            MemoryWait = static (_, _) => ValueTask.FromResult<Error?>(null),
        });
        var request = A.LaunchRequest().InDirectory(work).InWorktree(work).Unattended(step).Resuming(_session).Build() with { ByPerson = true };

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));

        var argv = Assert.Single(host.Started).Argv.ToList();
        var settings = argv.IndexOf("--settings") + 1;
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[settings], Token));
        return (string.Join(' ', argv.Skip(1).Where((_, i) => i + 1 != settings)).Replace(home.Path, "~", StringComparison.Ordinal),
            document.RootElement.GetProperty("permissions").GetRawText().Replace(home.Path, "~", StringComparison.Ordinal));
    }

    // why: 'no session' tells a card the conversation is lost for good; a setting that is missing can be put back
    [Fact]
    public async Task A_missing_setting_is_not_a_lost_conversation()
    {
        var config = Config();
        config["readOnlyRepos"] = new JsonArray("nowhere");
        var (launching, _) = await Setup("run_agent", """{"kind":"manual"}""", config);

        var again = await launching.Rebuild(Row(_next, "claude-code"), _next, _session, Token);

        Assert.True(again.IsError);
        Assert.NotEqual(SindriErrors.LaunchNoSession.Code, again.Error.Code, StringComparer.Ordinal);
        Assert.Contains("nowhere", again.Error.Message, StringComparison.Ordinal);
    }

    // why: "run_agent needs a 'repo'" sent a person to a step that was written right; the step before it gave nothing (issue 7132)
    [Theory]
    [InlineData("{{start.repo}}", "The step 'Pick the card' gave no repo")]
    [InlineData("{{trigger.payload.repo}}", "What started this run gave no repo")]
    public async Task A_step_that_was_given_no_repo_says_who_gave_none(string written, string says)
    {
        var config = Config();
        config["repo"] = written;
        var (launching, node) = await Setup("run_agent", """{"kind":"manual"}""", config);

        var launched = await launching.Launch(node, Token);
        var again = await launching.Rebuild(Row(_next, "claude-code"), _next, _session, Token);

        Assert.Empty(_launcher.Requests);
        Assert.True(again.IsError);
        Assert.All([launched.Launched.Failure!.Message, again.Error.Message], message =>
        {
            Assert.Contains(says, message, StringComparison.Ordinal);
            Assert.DoesNotContain("{{", message, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("run_skill", "claude-code")]
    public async Task What_cant_be_brought_back_says_to_run_the_step_again(string type, string target)
    {
        var (launching, _) = await Setup(type, """{"kind":"manual"}""");

        var again = await launching.Rebuild(Row(_next, target), _next, _session, Token);

        Assert.True(again.IsError);
        Assert.Contains("Run the step again", again.Error.Message, StringComparison.Ordinal);
        Assert.NotEqual(SindriErrors.LaunchNoSession.Code, again.Error.Code, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("cursor")]
    [InlineData("antigravity")]
    public async Task A_step_agent_of_another_harness_can_be_brought_back(string target)
    {
        var (launching, _) = await Setup("run_agent", """{"kind":"manual"}""");

        var again = await launching.Rebuild(Row(_next, target), _next, _session, Token);

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : null);
        Assert.Equal(target, again.Value.Agent.Value);
    }

    [Fact]
    public async Task A_timers_resume_of_a_continued_step_keeps_its_folder_and_model()
    {
        var origin = WorkflowRunId.Of(WorkflowSlug.From("timer-test"), revision: 1, occurrence: 7);
        var (launching, node) = await Setup("run_agent", $$$"""{"kind":"manual","fromNode":"agent","continue":{"origin":"{{{origin.Value}}}","previous":"interrupted"}}""");

        _ = await launching.Resume(node, _next, (_session, "opus"), "go on", Token);

        var request = Assert.Single(_launcher.Requests);
        Assert.Equal(RunAgentLaunches.WorktreeFor(NodeRunAddress.Of(origin, _agent), "/work/web"), request.Worktree);
        Assert.Equal("opus", request.Step!.Model);
        Assert.False(request.ByPerson);
        Assert.Equal(TimeSpan.FromMinutes(45), request.StepTimeout);
        Assert.Equal([Docs], request.Step.Policy!.ReadOnlyPaths);
    }

    [Fact]
    public async Task A_timers_resume_after_a_move_to_the_second_agent_never_takes_the_model_the_step_names()
    {
        var config = Config();
        _ = config.Remove("readOnlyRepos");
        config["agent"] = "claude-code";
        config["model"] = "a-model";
        var (launching, node) = await Setup("run_agent", """{"kind":"manual"}""", config);

        _ = await launching.Resume(node with { Pivot = true, From = "claude-code" }, _next, (_session, Model: null), "go on", Token);

        var request = Assert.Single(_launcher.Requests);
        Assert.Equal("codex", request.Agent.Value);
        Assert.Null(request.Step!.Model);
        Assert.Null(request.Task!.Model);
    }

    private static LaunchRow Row(LaunchId launch, string target) => new(
        launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From(target), "engine", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, _session, ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null,
        new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch), new LaunchStep { Run = RunId().Value, Node = _agent.Value }, Sequence: 1)
    {
        Model = "opus",
    };

    private static WorkflowRunId RunId() => WorkflowRunId.Of(WorkflowSlug.From("timer-test"), revision: 1, occurrence: 1);

    private async Task<(AgentNodeLaunching Launching, AgentNodeRef Node)> Setup(string type, string trigger, JsonObject? config = null)
    {
        var slice = new SliceHarness();
        _ = await slice.HoldLease();
        var workflows = new InMemoryWorkflowStore(slice.Clock);
        var runs = new InMemoryWorkflowRunStore(slice.Clock);
        var agent = new GraphNode(_agent, type, Title: null, config ?? Config(), OnFailure: null);
        var spec = new GraphSpec(Version: 1, "Timer test", Description: null, "unlimited", Resources: null, [new GraphNode(NodeId.From("start"), "manual", Title: "Pick the card", [], OnFailure: null), agent], [new GraphEdge(NodeId.From("start"), Output: null, _agent)]);
        _ = (await workflows.Create(_workflow, WorkflowSlug.From("timer-test"), spec, "owner", Token)).Value;
        _ = (await runs.Insert(new WorkflowRun(RunId(), _workflow, Revision: 1, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, slice.Clock.GetUtcNow(), EndedAt: null), Token)).Value;
        var approved = new SandboxSettings(Repos: new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["web"] = new(AllowPush: true) });   // the owner's half of a push; the node's own is the other
        var profile = new SindriProfile(1, "thor", Sandbox: approved, Repos: [new RepoEntry("web", "/work/web"), new RepoEntry("docs", Docs)], Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: AgentId.From("claude-code"))));
        var recorder = new AgentLaunchRecorder(slice.Store, slice.Held, slice.Events, new LaunchLiveness(), slice.Clock);
        var launching = new AgentNodeLaunching(
            new AgentNodeReading(runs, workflows, new GraphModelPortAdapter(new FakeModelPort())),
            new GraphResourceEnsurer(provisioner: null, workflows),
            new Approved(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml")),
            new AgentLaunchStart(
                new AgentLaunchWaiting(_launcher, new AgentRuntimeOptions(TimeSpan.FromSeconds(5)), recorder),
                recorder, new FakeRunDiff(), new AgentLaunchEnded(new NoLaunches(), new FakeAgentSessions(), new FakeSindriHome("/home/sindri"), slice.Store)),
            launcher: _launcher);
        return (launching, new AgentNodeRef(RunId(), _agent, ItemIndex: 0));
    }

    private sealed class Approved(LoadedProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) => ValueTask.FromResult<Result<LoadedProfile?>>(profile);
    }

    private sealed class NoLaunches : ILaunchViews
    {
        public ValueTask<Result<LaunchRow?>> Get(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<LaunchRow?>(value: null));

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForItem(ItemId item, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> ForRepo(RepoName repo, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<LaunchRow>>> Since(DateTimeOffset since, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
