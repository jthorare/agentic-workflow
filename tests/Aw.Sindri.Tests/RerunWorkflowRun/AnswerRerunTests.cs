using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Templates;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.RerunWorkflowRun;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.RerunWorkflowRun;

/// <summary>After "revise" serve re-runs the ended run from its plan step itself, once (#6370, #6373).</summary>
[Lane(TestLane.Unit)]
public sealed class AnswerRerunTests : IDisposable
{
    private static readonly WorkflowId _id = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("card-plan-build");
    private static readonly WorkflowRunId _source = WorkflowRunId.Of(_slug, 1, 1);
    private static readonly NodeId _question = NodeId.From("decision");

    private readonly SliceHarness _h = new();
    private readonly InMemoryWorkflowStore _workflows;
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly Starter _starter;
    private readonly CommandGateLock _gate = new();
    private readonly FakeGraphLaunchRuns _launches = new();

    public AnswerRerunTests()
    {
        _workflows = new InMemoryWorkflowStore(_h.Clock);
        _runs = new InMemoryWorkflowRunStore(_h.Clock);
        _starter = new Starter(_runs, _h.Clock);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _gate.Dispose();

    [Fact]
    public async Task A_revise_answer_starts_one_rerun_of_the_plan_step_with_the_plan_and_note()
    {
        await Ended();

        var started = await Reruns().Start(_source, Token);

        Assert.True(started.IsSuccess, started.IsError ? started.Error.Message : null);
        Assert.True(started.Value);
        var request = Assert.Single(_starter.Requests);
        Assert.Equal((1, WorkflowRunMode.Live), (request.Revision, request.Mode));
        var trigger = JsonNode.Parse(request.Trigger)!;
        Assert.Equal(("rerun", _source.Value, "work", "human:cli"), (Text(trigger["kind"]), Text(trigger["of"]), Text(trigger["fromNode"]), Text(trigger["by"])));
        Assert.Equal("Build this exact plan? the first plan", Text(trigger["input"]!["plan"]));
        Assert.Equal("keep the old column", Text(trigger["input"]!["reason"]));
        Assert.Equal("crd-1", Text(trigger["payload"]!["cardId"]));
        Assert.Empty(Notices());
    }

    [Fact]
    public async Task A_restart_between_the_end_and_the_start_gives_one_new_run()
    {
        await Ended();

        var first = await Reruns().StartEnded(Token);
        var again = await Reruns().StartEnded(Token);   // a second process, with nothing kept from the first
        var finish = await Reruns().Start(_source, Token);

        Assert.Equal((1, 0, false), (first.Value, again.Value, finish.Value));
        _ = Assert.Single(_starter.Requests);
    }

    [Fact]
    public async Task A_hand_rerun_at_the_same_moment_gives_one_new_run()
    {
        await Ended();
        var gate = new CommandGateAccess(_gate, _h.Clock);
        var hand = await gate.Enter(Token);   // a hand re-run is a gated command: it holds the gate while it starts
        Assert.NotNull(hand);

        var automatic = Reruns().Start(_source, Token).AsTask();
        _ = (await Rerun().Handle(new RerunWorkflowRunRequest(_source, "work", Input: null, "human:cli"), Token)).Value;
        hand.Dispose();

        Assert.False((await automatic).Value);
        _ = Assert.Single(_starter.Requests);
        Assert.Empty(Notices());
    }

    [Fact]
    public async Task A_start_that_is_refused_gives_one_needs_you_line_and_is_not_tried_again()
    {
        await Ended(cutRoute: true);

        var first = await Reruns().Start(_source, Token);
        _ = await Reruns().StartEnded(Token);
        _ = await Reruns().Start(_source, Token);

        Assert.False(first.Value);
        Assert.Empty(_starter.Requests);
        var notice = Assert.Single(Notices());
        Assert.Equal((_source.Value, "decision"), (Text(notice["run"]), Text(notice["node"])));
        Assert.Contains($"sindri wf rerun {_source.Value} --from work --input", Text(notice["body"]), StringComparison.Ordinal);
        Assert.Contains("SND-GRAPH-108", Text(notice["body"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_start_that_fails_for_now_is_tried_again_without_a_line()
    {
        await Ended();
        _starter.Fault = SindriErrors.EngineUnavailable.With("Temporal is not there yet");
        var reruns = Reruns();

        var failed = await reruns.StartEnded(Token);
        _starter.Fault = null;
        var retried = await reruns.StartEnded(Token);

        Assert.True(failed.IsError);
        Assert.Equal(1, retried.Value);
        _ = Assert.Single(_starter.Requests);
        Assert.Empty(Notices());
    }

    [Theory]
    [InlineData("build", "human:cli", WorkflowRunStatus.Succeeded)]
    [InlineData("revise", "timeout", WorkflowRunStatus.Succeeded)]
    [InlineData("revise", "human:cli", WorkflowRunStatus.Failed)]
    [InlineData("revise", "human:cli", WorkflowRunStatus.Cancelled)]
    public async Task Any_other_answer_or_end_starts_nothing(string answer, string by, WorkflowRunStatus status)
    {
        await Ended(answer, by, status);

        var started = await Reruns().Start(_source, Token);

        Assert.False(started.Value);
        Assert.Empty(_starter.Requests);
        Assert.Empty(Notices());
    }

    [Fact]
    public async Task The_pass_leaves_a_run_that_ended_over_seven_days_ago()
    {
        await Ended();
        _h.Clock.Advance(TimeSpan.FromDays(8));

        var passed = await Reruns().StartEnded(Token);

        Assert.Equal(0, passed.Value);
        Assert.Empty(_starter.Requests);
    }

    // why: a "revise" nobody's person gave would ask again, be answered the same way, and spend an agent each round with no end
    [Theory]
    [InlineData("session:mcp")]
    [InlineData("session:launch:LCH-00000000000000000000000000000001")]
    [InlineData("service:inbox-triage")]
    [InlineData("remote:pairing")]
    [InlineData("human:mate")]
    public async Task Only_a_persons_answer_starts_the_new_run(string by)
    {
        await Ended(by: by);

        var first = await Reruns().Start(_source, Token);
        var again = await Reruns().StartEnded(Token);

        Assert.Equal((false, 0), (first.Value, again.Value));
        Assert.Empty(_starter.Requests);
        var notice = Assert.Single(Notices());
        Assert.Equal((_source.Value, "decision"), (Text(notice["run"]), Text(notice["node"])));
        Assert.Contains($"sindri wf rerun {_source.Value} --from work --input", Text(notice["body"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_paired_phones_answer_starts_exactly_one()
    {
        const string Phone = "remote:dev_01a2ab71d4a5743f91a959493b142a11";
        await Ended(by: Phone);

        var first = await Reruns().Start(_source, Token);
        var again = await Reruns().StartEnded(Token);

        Assert.Equal((true, 0), (first.Value, again.Value));
        Assert.Equal(Phone, Text(JsonNode.Parse(Assert.Single(_starter.Requests).Trigger)!["by"]));
        Assert.Empty(Notices());
        Assert.Null(_h.Callers.Current);
    }

    private RerunWorkflowRunService Rerun() => new(_workflows, _runs, _starter, _h.Callers, skills: null, _launches);

    // a new one each time is what a restarted serve has: no cursor and nothing pending
    private AnswerReruns Reruns()
    {
        var questions = new AnswerRerunQuestions(_workflows, _runs, _h.Store, _h.Events);
        var notify = new LedgerNotifyPort(_h.Store, _h.Held, _h.Events, _h.Callers, _h.Profiles);
        var starter = new AnswerRerunStarter(new CommandGateAccess(_gate, _h.Clock), _runs, Rerun(), _h.Callers, notify, _h.Store, _h.Ids);
        return new AnswerReruns(questions, starter, new AnswerRerunPass(), _h.Store, _h.Events, _h.Clock);
    }

    private List<JsonNode> Notices() =>
        [.. _h.Store.Events.Where(static e => e.Envelope.Type == EventTypes.WorkflowNotify).Select(static e => JsonNode.Parse(e.Envelope.Payload)!)];

    private static string Text(JsonNode? node) => node!.GetValue<string>();

    private WorkflowRun Run(WorkflowRunId id, string card, WorkflowRunStatus status) =>
        new(id, _id, 1, $$$"""{"kind":"manual","by":"human:cli","payload":{"cardId":"{{{card}}}"}}""", status, Outputs: null, Error: null, ItemId: null, _h.Clock.GetUtcNow(), _h.Clock.GetUtcNow(),
            Mode: WorkflowRunMode.Live);

    // the source run as the engine leaves it: its rows, the question it asked and the event that says it ended
    private async Task Ended(string answer = "revise", string by = "human:cli", WorkflowRunStatus status = WorkflowRunStatus.Succeeded, bool cutRoute = false)
    {
        _ = await _h.HoldLease();
        _ = (await _workflows.Create(_id, _slug, GraphTemplates.Find("board-plan-build")!.Spec, "owner", Token)).Value;
        _ = (await _workflows.Activate(_id, 1, Token)).Value;
        _ = (await _runs.Insert(Run(_source, "crd-1", status), Token)).Value;
        var decision = new JsonObject { ["answer"] = answer, ["answeredBy"] = by, ["note"] = "keep the old column" }.ToJsonString();
        (string Node, string Output)[] ran =
        [
            ("start", "{}"), ("card", "{}"), ("route", """{"result":{"act":true}}"""), ("act", """{"result":true}"""), ("work", """{"summary":"the first plan"}"""), ("decision", decision),
        ];
        foreach (var (node, output) in ran)
        {
            var cut = cutRoute && node == "route";
            _ = (await _runs.RecordNodeRun(new NodeRun(_source, NodeId.From(node), 0, NodeRunStatus.Succeeded, Input: null, output, cut, Error: null, Usage: null), Token)).Value;
        }

        var asked = new WorkflowQuestionPayload(_source, _question, "Build this exact plan? the first plan", ["build", "revise", "stop"], "stop", TimeoutAt: null, "service:workflow");
        await Append(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, _source, _question));
        var finished = new WorkflowRunFinishedPayload(_source, RunWords.Of(status), Error: null, "service:workflow", WorkflowRunMode.Live);
        await Append(EventTypes.WorkflowRunFinished, finished, $"{EventTypes.WorkflowRunFinished}:{_source.Value}");
    }

    private async Task Append<TPayload>(string type, TPayload payload, string key) =>
        _ = (await _h.Store.Append(_h.Events.Entry(type, payload, key), _h.Held.Current!, Token)).Value;

    /// <summary>Admits the run into the store like the real starter and records each admitted request.</summary>
    private sealed class Starter(InMemoryWorkflowRunStore runs, TimeProvider clock) : IGraphRunStarter
    {
        public List<GraphStartRequest> Requests { get; } = [];

        public Error? Fault { get; set; }

        public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
        {
            if (Fault is { } fault)
            {
                return fault;
            }

            var id = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
            var run = new WorkflowRun(id, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null,
                Mode: request.Mode, TestOptions: request.TestOptions);
            var admitted = await runs.Admit(run, request.Concurrency, cancellationToken);
            if (admitted.IsError)
            {
                return admitted.Error;
            }

            Requests.Add(request);
            return new GraphStart(admitted.Value, id);
        }
    }
}
