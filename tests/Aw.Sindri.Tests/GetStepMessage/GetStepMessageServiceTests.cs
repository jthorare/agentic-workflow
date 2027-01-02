using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.GetStepMessage;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetStepMessage;

/// <summary>Issue 6762: the last message of an ended agent step, from the conversation Sindri recorded for it.</summary>
[Lane(TestLane.Unit)]
public sealed class GetStepMessageServiceTests
{
    private const string Mine = "11111111-1111-4111-8111-111111111111";
    private const string Other = "22222222-2222-4222-8222-222222222222";
    private const string Folder = "/work/api/.claude/worktrees/wf-morning-check-1";

    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");
    private static readonly WorkflowRunId _run = WorkflowRunId.Of(_slug, 1, 1);
    private static readonly WorkflowRunId _rerun = WorkflowRunId.Of(_slug, 1, 2);
    private static readonly NodeId _build = NodeId.From("build");

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly InMemoryWorkflowStore _workflows;
    private readonly List<LaunchRow> _launches = [];
    private readonly Conversations _said = new();

    public GetStepMessageServiceTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _workflows = new InMemoryWorkflowStore(_clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task Run(WorkflowRunId? id = null, string trigger = """{"kind":"manual"}""")
    {
        if (id is null)
        {
            var spec = new GraphSpec(Version: 1, Name: "Morning check", Description: null, Concurrency: null, Resources: null,
                Nodes: [Node("start", "code"), Node("build", "run_agent"), Node("review", "run_skill")],
                Edges: [new GraphEdge(NodeId.From("start"), Output: null, _build), new GraphEdge(_build, Output: null, NodeId.From("review"))]);
            _ = (await _workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        }

        var now = _clock.GetUtcNow();
        _ = (await _runs.Insert(new WorkflowRun(id ?? _run, _id, 1, trigger, WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, now, now), Token)).Value;
    }

    private static GraphNode Node(string id, string type) => new(NodeId.From(id), type, Title: id + " it", []);

    private async Task Step(string node, NodeRunStatus status = NodeRunStatus.Succeeded, string? output = "{}", int minute = 1, int item = 0, WorkflowRunId? run = null, string repo = "api") =>
        _ = (await _runs.RecordNodeRun(
            new NodeRun(run ?? _run, NodeId.From(node), item, status, new JsonObject { ["repo"] = repo, ["prompt"] = "go" }.ToJsonString(), output, Truncated: false, Error: null, Usage: null)
            {
                StartedAt = KnownInstants.Epoch,
                EndedAt = status == NodeRunStatus.Running ? null : KnownInstants.Epoch.AddMinutes(minute),
            }, Token)).Value;

    private void Launch(string node, string? session, string agent = "claude-code", int minute = 0, int item = 0, bool reported = false, string? folder = Folder) =>
        _launches.Add(new LaunchRow(LaunchId.From("LCH-" + (_launches.Count + 1).ToString("x32", System.Globalization.CultureInfo.InvariantCulture)), A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From(agent), "engine",
            LaunchState.Started, KnownInstants.Epoch.AddMinutes(minute), OutcomeAt: null, Code: null, Message: null, Stage: null,
            SessionId: session is null || reported ? null : SessionId.From(session), ReportedSessionId: session is null || !reported ? null : SessionId.From(session), TabTitle: null, Viewer: null, Late: false, Attach: null,
            CatalogSource: null, ArgvHash: null, new LaunchEnd(SessionEndReason.Exit, ExitCode: 0, KnownInstants.Epoch), new LaunchStep(State: node, Run: _run.Value, Node: node) { LoopItem = item }, Sequence: _launches.Count + 1)
        {
            Folder = folder,
        });

    private async Task<Result<GetStepMessageResponse>> Ask(GetStepMessageRequest request, CallerClass caller = CallerClass.Human, string? repo = null)
    {
        var ids = new SequentialIdGenerator();
        var context = new CallerContext(caller, Terminal: false, "test", ids.New<CommandId>(), ids.New<CorrelationId>(), repo is null ? null : RepoName.From(repo));
        return await new GetStepMessageService(_runs, _workflows, new LaunchViews(_launches), _said, new WorkFolders(), new FixedCallerContextAccessor(context)).Handle(request, Token);
    }

    private async Task<GetStepMessageResponse> Read(string? node = null, int item = 0, WorkflowRunId? run = null)
    {
        var answer = await Ask(new GetStepMessageRequest(run ?? _run, node is null ? null : NodeId.From(node), item));
        Assert.True(answer.IsSuccess, answer.IsError ? answer.Error.Message : null);
        return answer.Value;
    }

    [Theory]
    [InlineData(NodeRunStatus.Succeeded)]
    [InlineData(NodeRunStatus.Failed)]
    [InlineData(NodeRunStatus.Cancelled)]
    public async Task An_ended_agent_step_answers_its_agents_last_message(NodeRunStatus status)
    {
        await Run();
        await Step("build", status);
        Launch("build", Mine);
        _said.Say(Mine, "Which export format do you want?");

        var read = await Read("build");

        Assert.Equal(("said", "build it", "Which export format do you want?", false), (read.State, read.Title, read.Text, read.Cut));
    }

    [Fact]
    public async Task A_session_id_in_the_steps_output_is_never_read()
    {
        await Run();
        await Step("build", output: $$"""{"sessionId":"{{Other}}"}""");
        Launch("build", Mine);
        _said.Say(Mine, "mine");
        _said.Say(Other, "another conversation");

        Assert.Equal("mine", (await Read("build")).Text);
        Assert.Equal([Mine], _said.Asked);
    }

    [Fact]
    public async Task A_step_with_no_recorded_conversation_says_so_and_reads_none_from_its_output()
    {
        await Run();
        await Step("build", output: $$"""{"sessionId":"{{Other}}"}""");
        _said.Say(Other, "another conversation");

        var read = await Read("build");

        Assert.Equal("unrecorded", read.State);
        Assert.Null(read.Text);
        Assert.Empty(_said.Asked);
    }

    [Theory]
    [InlineData("codex")]
    [InlineData("cursor")]
    [InlineData("antigravity")]
    public async Task Another_agents_reported_conversation_is_read_and_one_that_reported_none_does_not_fail(string agent)
    {
        await Run();
        await Step("build");
        Launch("build", session: null, agent);
        Assert.Equal("unrecorded", (await Read("build")).State);

        Launch("build", Mine, agent, minute: 1, reported: true);
        Assert.Equal("missing", (await Read("build")).State);

        _said.Say(Mine, "Done.");
        Assert.Equal(("said", "Done."), ((await Read("build")).State, (await Read("build")).Text));
    }

    [Fact]
    public async Task A_step_that_went_on_with_another_agent_answers_the_newest_ones_message()
    {
        await Run();
        await Step("build");
        Launch("build", Other, "codex", minute: 5);
        Launch("build", Mine, minute: 1);
        _said.Say(Mine, "first");
        _said.Say(Other, "second");

        Assert.Equal("second", (await Read("build")).Text);
    }

    [Fact]
    public async Task Each_item_of_a_loop_has_its_own_message()
    {
        await Run();
        await Step("build", item: 1);
        await Step("build", item: 2);
        Launch("build", Mine, item: 1);
        Launch("build", Other, item: 2);
        _said.Say(Mine, "one");
        _said.Say(Other, "two");

        Assert.Equal(("one", "two"), ((await Read("build", 1)).Text, (await Read("build", 2)).Text));
    }

    [Fact]
    public async Task A_step_a_rerun_copied_answers_the_message_of_the_run_it_ran_in()
    {
        await Run();
        await Step("start");
        await Step("build");
        Launch("build", Mine);
        _said.Say(Mine, "from the first run");
        await Run(_rerun, $$"""{"kind":"rerun","of":"{{_run.Value}}","fromNode":"review"}""");
        await Step("build", run: _rerun);

        Assert.Equal("from the first run", (await Read("build", run: _rerun)).Text);
    }

    [Fact]
    public async Task With_no_step_named_the_agent_step_that_ended_last_answers()
    {
        await Run();
        await Step("review", minute: 9);
        await Step("build", minute: 3);
        Launch("build", Mine);
        Launch("review", Other);
        _said.Say(Mine, "built");
        _said.Say(Other, "reviewed");

        var read = await Read();

        Assert.Equal((NodeId.From("review"), "reviewed"), (read.Node, read.Text));
    }

    [Fact]
    public async Task While_a_later_agent_step_runs_the_one_that_ended_answers()
    {
        await Run();
        await Step("build");
        await Step("review", NodeRunStatus.Running, output: null);
        Launch("build", Mine);
        Launch("review", Other);
        _said.Say(Mine, "built");
        _said.Say(Other, "half a review");

        Assert.Equal(("said", _build, "built"), ((await Read()).State, (await Read()).Node, (await Read()).Text));
        Assert.Equal("running", (await Read("review")).State);
        Assert.DoesNotContain(Other, _said.Asked, StringComparer.Ordinal);
    }

    [Fact]
    public async Task While_the_first_agent_step_runs_nothing_is_read()
    {
        await Run();
        await Step("build", NodeRunStatus.Running, output: null);
        Launch("build", Mine);
        _said.Say(Mine, "half a plan");

        Assert.Equal("running", (await Read()).State);
        Assert.Empty(_said.Asked);
    }

    [Theory]
    [InlineData("/work/api", 1)]        // another folder of the same repo
    [InlineData(Folder + "/src", 1)]
    [InlineData(null, 1)]               // the transcript names none, as Cursor's
    [InlineData(Folder, -1)]            // it began before the step
    [InlineData(Folder, null)]          // the transcript doesn't say when
    public async Task A_conversation_that_is_not_the_steps_own_counts_as_not_recorded(string? folder, int? beganSecond)
    {
        await Run();
        await Step("build");
        Launch("build", Mine);
        _said.Say(Mine, "from elsewhere", folder, beganSecond);

        var read = await Read("build");

        Assert.Equal(("unrecorded", null), (read.State, read.Text));
    }

    [Fact]
    public async Task A_step_whose_folder_was_not_recorded_reads_no_conversation()
    {
        await Run();
        await Step("build");
        Launch("build", Mine, folder: null);
        _said.Say(Mine, "built");

        Assert.Equal("unrecorded", (await Read("build")).State);
        Assert.Empty(_said.Asked);
    }

    [Fact]
    public async Task A_conversation_that_began_with_the_step_is_its_own()
    {
        await Run();
        await Step("build");
        Launch("build", Mine);
        _said.Say(Mine, "built", Folder + "/", beganSecond: 0);

        Assert.Equal("built", (await Read("build")).Text);
    }

    [Fact]
    public async Task A_step_without_an_agent_has_no_message()
    {
        await Run();
        await Step("start");

        Assert.Equal(("none", "none"), ((await Read()).State, (await Read("start")).State));
    }

    [Fact]
    public async Task A_long_message_says_that_its_start_was_cut()
    {
        await Run();
        await Step("build");
        Launch("build", Mine);
        _said.Say(Mine, "..." + new string('x', IAgentLastMessage.MaxCharacters));

        Assert.True((await Read("build")).Cut);
    }

    [Theory]
    [InlineData("api", true)]
    [InlineData("web", false)]
    [InlineData(null, false)]
    public async Task A_session_reads_only_the_steps_of_its_own_repo(string? repo, bool allowed)
    {
        await Run();
        await Step("build", repo: "api");
        Launch("build", Mine);
        _said.Say(Mine, "built");

        var answer = await Ask(new GetStepMessageRequest(_run, _build), CallerClass.Session, repo);

        Assert.Equal(allowed, answer.IsSuccess);
        Assert.Equal(allowed ? [Mine] : [], _said.Asked);
        if (!allowed)
        {
            Assert.Equal("SND-AUTH-002", answer.Error.Code);
        }
    }

    [Fact]
    public async Task The_conversation_is_read_as_one_of_the_agent_that_was_launched()
    {
        await Run();
        await Step("build");
        Launch("build", Mine, agent: "codex");
        _said.Say(Mine, "Done.");

        Assert.Equal("Done.", (await Ask(new GetStepMessageRequest(_run))).Value.Text);
        Assert.Equal(["codex"], _said.Agents);
    }

    [Fact]
    public async Task An_unknown_run_is_refused() =>
        Assert.Equal("SND-GRAPH-101", (await Ask(new GetStepMessageRequest(_run))).Error.Code);

    private sealed class Conversations : IAgentConversations
    {
        private readonly Dictionary<string, AgentConversation> _kept = new(StringComparer.Ordinal);

        internal List<string> Asked { get; } = [];

        internal List<string?> Agents { get; } = [];

        internal void Say(string session, string text, string? folder = Folder, int? beganSecond = 1) =>
            _kept[session] = new AgentConversation(text, folder, beganSecond is { } second ? KnownInstants.Epoch.AddSeconds(second) : null);

        public ValueTask<AgentConversation?> Read(string agentSession, AgentId? agent, CancellationToken cancellationToken)
        {
            Asked.Add(agentSession);
            Agents.Add(agent?.Value);
            return ValueTask.FromResult(_kept.GetValueOrDefault(agentSession));
        }
    }

    private sealed class LaunchViews(List<LaunchRow> rows) : IViewReader
    {
        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. rows.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
