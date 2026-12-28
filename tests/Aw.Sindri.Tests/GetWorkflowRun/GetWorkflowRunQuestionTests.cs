using Aw.Kernel.Testing;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.GetWorkflowRun;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.GetWorkflowRun;

/// <summary>The run read carries the question a waiting step asks, until it is answered (issue 5813).</summary>
[Lane(TestLane.Unit)]
public sealed class GetWorkflowRunQuestionTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("sum@1:2");
    private static readonly NodeId _ask = NodeId.From("signoff");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_running_step_that_asked_shows_the_question_until_answered()
    {
        var clock = new FakeTimeProvider();
        var slice = new SliceHarness();
        var grant = await slice.HoldLease();
        var runs = new InMemoryWorkflowRunStore(clock);
        _ = (await runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, clock.GetUtcNow(), EndedAt: null), Token)).Value;
        _ = (await runs.RecordNodeRun(new NodeRun(_run, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
        var asked = new WorkflowQuestionPayload(_run, _ask, "Ship?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow") { Observed = "Green.", Recommended = "yes" };
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, _run, _ask)), grant, Token)).Value;
        var service = new GetWorkflowRunService(runs, new InMemoryWorkflowStore(clock), new FakeLaunchFiles(), new FakeAgentNodeControl(), asks: new QuestionAsks(new ViewsHarness().Views, slice.Store, slice.Events));

        var waiting = (await service.Handle(new GetWorkflowRunRequest(_run), Token)).Value;
        var step = Assert.Single(waiting.Nodes);
        Assert.Equal(("waiting", "waiting"), (waiting.Status, step.Status));
        var open = step.Question!;

        Assert.Equal(("Ship?", "Green.", "yes"), (open.Question, open.Observed, open.Recommended));
        Assert.Equal(["yes", "no"], open.Choices);

        var answered = new WorkflowAnsweredPayload(_run, _ask, "yes", "human:app");
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.WorkflowAnswered, answered, QuestionAsks.Key(EventTypes.WorkflowAnswered, _run, _ask)), grant, Token)).Value;

        Assert.Null(Assert.Single((await service.Handle(new GetWorkflowRunRequest(_run), Token)).Value.Nodes).Question);
    }

    [Fact]
    public async Task A_run_that_ended_with_an_unanswered_question_never_reads_as_waiting()
    {
        var clock = new FakeTimeProvider();
        var slice = new SliceHarness();
        var grant = await slice.HoldLease();
        var runs = new InMemoryWorkflowRunStore(clock);
        _ = (await runs.Insert(new WorkflowRun(_run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Failed, Outputs: null, Error: "timed out", ItemId: null, clock.GetUtcNow(), clock.GetUtcNow()), Token)).Value;
        _ = (await runs.RecordNodeRun(new NodeRun(_run, _ask, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
        var asked = new WorkflowQuestionPayload(_run, _ask, "Ship?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = LaunchId.From("LCH-00000000000000000000000000000001") };
        _ = (await slice.Store.Append(slice.Events.Entry(EventTypes.WorkflowQuestion, asked, QuestionAsks.Key(EventTypes.WorkflowQuestion, _run, _ask)), grant, Token)).Value;
        var service = new GetWorkflowRunService(runs, new InMemoryWorkflowStore(clock), new FakeLaunchFiles(), new FakeAgentNodeControl(), asks: new QuestionAsks(new ViewsHarness().Views, slice.Store, slice.Events));

        var read = (await service.Handle(new GetWorkflowRunRequest(_run), Token)).Value;

        Assert.Equal("failed", read.Status);
        Assert.Null(Assert.Single(read.Nodes).Question);
    }
}
