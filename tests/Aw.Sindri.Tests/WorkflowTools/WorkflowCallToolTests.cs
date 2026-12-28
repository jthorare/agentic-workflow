using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Services;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Features.RunWorkflow;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Mcp;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.RunWorkflow;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.WorkflowTools;

/// <summary>workflow_call (issue 6774): one call that starts a workflow once per request id and answers its status and result.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowCallToolTests : IDisposable
{
    private const string Question = "Ship it?";
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("add");

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly Starter _starter;
    private readonly Waits _waits;
    private readonly SequentialIdGenerator _ids = new();
    private readonly NoLaunches _launches = new();
    private readonly AsyncLocalCallerContextAccessor _callers;
    private readonly ServiceProvider _services;

    public WorkflowCallToolTests()
    {
        _workflows = new InMemoryWorkflowStore(_clock);
        _runs = new InMemoryWorkflowRunStore(_clock);
        _starter = new Starter(_runs, TimeProvider.System);
        _waits = new Waits(_runs);
        _callers = new AsyncLocalCallerContextAccessor(_ids);
        _services = Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task A_run_that_succeeds_answers_the_output_of_its_one_end_node_as_the_result()
    {
        await Create(Spec());
        _waits.End = (WorkflowRunStatus.Succeeded, "{\"sum\":{\"total\":3}}", null);

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal("succeeded", Text(answer, "status"));
        Assert.Equal(3, answer["result"]!["total"]!.GetValue<int>());
        Assert.Null(answer["error"]);
        var trigger = JsonNode.Parse((await _runs.Get(WorkflowRunId.From(Text(answer, "run")), Token)).Value.Trigger)!;
        Assert.Equal("session:s1", trigger["by"]!.GetValue<string>());
        Assert.Equal("r1", trigger["call"]!["requestId"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("{\"result\":{\"passed\":true,\"total\":3}}", "{\"passed\":true,\"total\":3}")]
    [InlineData("{\"result\":3}", "3")]
    [InlineData("{\"result\":3,\"log\":4}", "{\"result\":3,\"log\":4}")]
    [InlineData("{\"answer\":3}", "{\"answer\":3}")]
    public async Task A_result_node_whose_only_output_is_result_gives_that_value_and_any_other_gives_its_outputs(string outputs, string expected)
    {
        await Create(Spec());
        _waits.End = (WorkflowRunStatus.Succeeded, $"{{\"sum\":{outputs}}}", null);

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal(expected, answer["result"]!.ToJsonString());
    }

    [Fact]
    public async Task With_two_end_nodes_and_no_result_the_result_is_keyed_by_node()
    {
        var spec = Spec() with { Nodes = [.. Spec().Nodes, Node("other", "notify")], Edges = [.. Spec().Edges, new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("other"))] };
        await Create(spec);
        _waits.End = (WorkflowRunStatus.Succeeded, "{\"sum\":{\"total\":3}}", null);

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal(3, answer["result"]!["sum"]!["total"]!.GetValue<int>());
    }

    // the review tool (issue 6774): the calling agent gets the answer of its one call, so it goes on in the same conversation
    [Fact]
    public async Task A_call_of_the_review_waits_and_answers_the_verdict_as_the_result()
    {
        await Create(GraphTemplates.Find("pr-review")!.Spec);
        _waits.End = (WorkflowRunStatus.Succeeded, "{\"report\":{\"result\":{\"verdict\":\"needsChanges\"}}}", null);

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { pull = "acme/app#1" }));

        Assert.Equal("succeeded", Text(answer, "status"));
        // why 'Contains': text in a result is fenced as untrusted
        Assert.Contains("needsChanges", answer["result"]!["verdict"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_run_answers_failed_with_its_error()
    {
        await Create(Spec());
        _waits.End = (WorkflowRunStatus.Failed, null, "node 'sum' failed");

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal("failed", Text(answer, "status"));
        Assert.Contains("node 'sum' failed", Text(answer, "error"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_slow_run_answers_running_and_the_same_id_waits_again_without_a_second_run()
    {
        await Create(Spec());

        var first = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }), ("waitSeconds", 1));
        _waits.End = (WorkflowRunStatus.Succeeded, "{\"sum\":{\"total\":3}}", null);
        await using var restarted = Build();
        var second = await Call(restarted, ("workflow", "add"), ("requestId", "r1"), ("inputs", new { b = 2, a = 1 }));

        Assert.Equal("running", Text(first, "status"));
        Assert.Equal("succeeded", Text(second, "status"));
        Assert.Equal(Text(first, "run"), Text(second, "run"));
        _ = Assert.Single(_starter.Requests);
        Assert.Equal(1, _waits.Asked[0].TimeoutSeconds);
        Assert.Equal(45, _waits.Asked[1].TimeoutSeconds);
    }

    [Fact]
    public async Task Two_calls_with_one_id_at_the_same_moment_start_one_run()
    {
        await Create(Spec(concurrency: "unlimited"));
        _starter.Delay = TimeSpan.FromMilliseconds(50);

        var both = await Task.WhenAll(
            Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 })),
            Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 })));

        _ = Assert.Single(_starter.Requests);
        Assert.Equal(Text(both[0], "run"), Text(both[1], "run"));
    }

    [Theory]
    [InlineData("add", 5)]
    [InlineData("other", 1)]
    public async Task The_same_id_with_other_inputs_or_another_workflow_is_refused(string workflow, int a)
    {
        await Create(Spec());
        _ = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        var answer = await Call(("workflow", workflow), ("requestId", "r1"), ("inputs", new { a, b = 2 }));

        Assert.Equal(SindriErrors.GraphRequestIdReused.Code, Text(answer, "code"));
        _ = Assert.Single(_starter.Requests);
    }

    [Theory]
    [InlineData("{\"a\":1}", "'b'")]
    [InlineData("{\"a\":1,\"b\":2,\"c\":3}", "'c'")]
    [InlineData("{\"a\":\"one\",\"b\":2}", "'a' must be a number")]
    [InlineData("{}", "'a'")]
    public async Task Wrong_inputs_are_refused_before_anything_starts_and_the_allowed_ones_are_named(string inputs, string names)
    {
        await Create(Spec());

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", JsonNode.Parse(inputs)!));

        Assert.Equal(SindriErrors.GraphInputsRefused.Code, Text(answer, "code"));
        Assert.Contains(names, Text(answer, "message"), StringComparison.Ordinal);
        Assert.Contains("a (number), b (number), note (string, optional)", Text(answer, "message"), StringComparison.Ordinal);
        Assert.Empty(_starter.Requests);
    }

    [Fact]
    public async Task A_workflow_that_declares_no_inputs_takes_none()
    {
        await Create(new GraphSpec(1, "Add", Description: null, Concurrency: null, Resources: null, [Node("start", "manual")], []));

        var refused = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1 }));
        var taken = await Call(("workflow", "add"), ("requestId", "r2"));

        Assert.Equal(SindriErrors.GraphInputsRefused.Code, Text(refused, "code"));
        Assert.Equal("running", Text(taken, "status"));
    }

    [Fact]
    public async Task A_busy_one_per_workflow_is_refused_and_the_same_id_starts_it_later()
    {
        await Create(Spec(concurrency: "one-per-workflow"));
        _ = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        var busy = await Call(("workflow", "add"), ("requestId", "r2"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal(SindriErrors.GraphRunBusy.Code, Text(busy, "code"));
    }

    [Fact]
    public async Task A_question_answers_asks_and_says_that_a_person_answers()
    {
        await Create(Spec());
        _waits.Asks = Question;

        var answer = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal("asks", Text(answer, "status"));
        Assert.Contains(Question, answer["asks"]!["questions"]![0]!["question"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("person", answer["asks"]!["answeredBy"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeat_while_a_question_is_open_waits_for_the_run_to_move_before_it_answers_asks_again()
    {
        await Create(Spec());
        _waits.Asks = Question;
        _ = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));
        _waits.Asked.Clear();

        var again = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }), ("waitSeconds", 30));

        Assert.Equal("asks", Text(again, "status"));
        Assert.Contains(_waits.Asked, static w => w.After == 7 && w.TimeoutSeconds == 30);
    }

    [Fact]
    public async Task A_repeat_answers_how_the_run_ended_when_the_question_is_answered_during_the_wait()
    {
        await Create(Spec());
        _waits.Asks = Question;
        _ = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));
        _waits.Moves = (WorkflowRunStatus.Succeeded, "{\"sum\":{\"total\":3}}", null);

        var again = await Call(("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal("succeeded", Text(again, "status"));
    }

    [Theory]
    [InlineData("session:launch:LCH-0000000000000000000000000000000a", "session:launch:LCH-0000000000000000000000000000000b")]
    [InlineData("session:mcp", "session:http")]
    public async Task Another_session_with_the_same_id_and_inputs_gets_its_own_run(string first, string second)
    {
        await Create(Spec(concurrency: "unlimited"));

        var mine = await As(first, repo: null, ("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));
        var theirs = await As(second, repo: null, ("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 9, b = 2 }));

        Assert.NotEqual(Text(mine, "run"), Text(theirs, "run"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Sessions_of_two_repositories_with_the_same_id_get_their_own_runs()
    {
        await Create(Spec(concurrency: "unlimited"));

        var mine = await As("session:mcp", "one", ("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));
        var theirs = await As("session:mcp", "two", ("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.NotEqual(Text(mine, "run"), Text(theirs, "run"), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_resume_of_the_same_conversation_finds_its_run_again()
    {
        await Create(Spec(concurrency: "unlimited"));
        _launches.Conversations["LCH-0000000000000000000000000000000a"] = "claude-code/c1";
        _launches.Conversations["LCH-0000000000000000000000000000000b"] = "claude-code/c1";

        var before = await As("session:launch:LCH-0000000000000000000000000000000a", repo: null, ("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));
        var after = await As("session:launch:LCH-0000000000000000000000000000000b", repo: null, ("workflow", "add"), ("requestId", "r1"), ("inputs", new { a = 1, b = 2 }));

        Assert.Equal(Text(before, "run"), Text(after, "run"));
        _ = Assert.Single(_starter.Requests);
    }

    [Theory]
    [InlineData("workflow")]
    [InlineData("requestId")]
    public async Task A_call_without_a_workflow_or_a_request_id_is_refused(string missing)
    {
        var pairs = new (string Name, object Value)[] { ("workflow", "add"), ("requestId", "r1") }.Where(p => p.Name != missing).ToArray();

        var result = await WorkflowCallTool.Call(_services, Arguments(pairs), Token);

        Assert.True(result.IsError);
        Assert.Empty(_starter.Requests);
    }

    private static Dictionary<string, JsonElement> Arguments((string Name, object Value)[] pairs) =>
        pairs.ToDictionary(static p => p.Name, static p => JsonSerializer.SerializeToElement(p.Value), StringComparer.Ordinal);

    private static string Text(JsonNode answer, string name) => answer[name]!.GetValue<string>();

    private static GraphNode Node(string id, string type, JsonObject? config = null) => new(NodeId.From(id), type, Title: null, config ?? []);

    private static GraphSpec Spec(string? concurrency = null) => new(1, "Add", Description: null, concurrency, Resources: null,
        [Node("start", "manual", new JsonObject { ["inputs"] = new JsonObject { ["a"] = "number", ["b"] = "number", ["note"] = "string?" } }), Node("sum", "notify")],
        [new GraphEdge(NodeId.From("start"), Output: null, NodeId.From("sum"))]);

    private Task<JsonNode> Call(params (string Name, object Value)[] pairs) => Call(_services, pairs);

    private Task<JsonNode> Call(ServiceProvider services, params (string Name, object Value)[] pairs) => Call(services, "session:s1", repo: null, pairs);

    private Task<JsonNode> As(string actor, string? repo, params (string Name, object Value)[] pairs) => Call(_services, actor, repo, pairs);

    private async Task<JsonNode> Call(ServiceProvider services, string actor, string? repo, (string Name, object Value)[] pairs)
    {
        var launch = actor.StartsWith("session:launch:", StringComparison.Ordinal) ? LaunchId.From(actor["session:launch:".Length..]) : (LaunchId?)null;
        var scope = repo is null ? (RepoName?)null : RepoName.From(repo);
        using var caller = _callers.Enter(new CallerContext(CallerClass.Session, Terminal: false, actor, _ids.New<CommandId>(), _ids.New<CorrelationId>(), scope, launch));
        var result = await WorkflowCallTool.Call(services, Arguments(pairs), Token);
        return JsonNode.Parse(result.StructuredContent!.Value.GetRawText())!;   // why: every tool result carries structuredContent
    }

    // a new one stands for Sindri after a restart: new services over the same stores
    private ServiceProvider Build() => new ServiceCollection().AddSingleton(SindriJson.CreateOptions())
        .AddSingleton<ICallerContextAccessor>(_callers)
        .AddSingleton<IService<RunWorkflowRequest, RunWorkflowResponse>>(new RunWorkflowService(_workflows, _runs, _starter, _launches, _callers, _clock, new FixtureChecker()))
        .AddSingleton<IService<WaitForWorkflowRunRequest, WaitForWorkflowRunResponse>>(_waits)
        .BuildServiceProvider();

    private async Task Create(GraphSpec spec)
    {
        _ = (await _workflows.Create(_id, _slug, spec, "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
    }

    private sealed class NoLaunches : IGraphLaunchRuns
    {
        public ValueTask<Result<BoardCardId?>> CardOf(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success<BoardCardId?>(value: null));

        public Dictionary<string, string> Conversations { get; } = new(StringComparer.Ordinal);

        public ValueTask<Result<string?>> ConversationOf(LaunchId launch, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Results.Success(Conversations.GetValueOrDefault(launch.Value)));
        }

        public ValueTask<Result<WorkflowRunId?>> RunOf(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkflowRunId?>>((WorkflowRunId?)null);
    }

    private sealed class Starter(InMemoryWorkflowRunStore runs, TimeProvider clock) : IGraphRunStarter
    {
        public List<GraphStartRequest> Requests { get; } = [];

        public TimeSpan Delay { get; set; }

        public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            await Task.Delay(Delay, clock, cancellationToken);
            var id = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            var run = new WorkflowRun(id, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null);
            var admitted = await runs.Admit(run, request.Concurrency, cancellationToken);
            if (admitted.IsSuccess && admitted.Value != GraphStartKind.Skipped)
            {
                Requests.Add(request);
            }

            return admitted.IsError ? admitted.Error : new GraphStart(admitted.Value, id);
        }
    }

    // stands for the wait service: the run has ended or asks when a test says so, else the wait is over
    private sealed class Waits(InMemoryWorkflowRunStore runs) : IService<WaitForWorkflowRunRequest, WaitForWorkflowRunResponse>
    {
        public (WorkflowRunStatus Status, string? Outputs, string? Error)? End { get; set; }

        public string? Asks { get; set; }

        // how the run ends once a caller waits past the open question
        public (WorkflowRunStatus Status, string? Outputs, string? Error)? Moves { get; set; }

        public List<WaitForWorkflowRunRequest> Asked { get; } = [];

        public async ValueTask<Result<WaitForWorkflowRunResponse>> Handle(WaitForWorkflowRunRequest request, CancellationToken cancellationToken)
        {
            Asked.Add(request);
            _ = (await runs.Get(request.Run, cancellationToken)).Value;
            if (request.After is not null)
            {
                End = Moves;
                Asks = Moves is null ? Asks : null;
            }

            if (End is { } end)
            {
                var status = end.Status == WorkflowRunStatus.Succeeded ? "succeeded" : "failed";
                return new WaitForWorkflowRunResponse(request.Run, status, [], end.Outputs is null ? null : JsonNode.Parse(end.Outputs), end.Error, TimedOut: false, WaitForWorkflowRunResponse.Ended, 0);
            }

            return Asks is { } question && request.After is not >= 7
                ? new WaitForWorkflowRunResponse(request.Run, "waiting", [new WaitedQuestion(request.Run, NodeId.From("sum"), Item: null, 7, question, ["yes"], Observed: null, Recommended: null, FreeText: false)], Outputs: null, Error: null, TimedOut: false, WaitForWorkflowRunResponse.Question, 0)
                : new WaitForWorkflowRunResponse(request.Run, "running", [], Outputs: null, Error: null, TimedOut: true, WaitForWorkflowRunResponse.Timeout, 1);
        }
    }
}
