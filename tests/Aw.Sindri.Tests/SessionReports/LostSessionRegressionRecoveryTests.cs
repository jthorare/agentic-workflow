using System.Text;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Features.WorkflowResume;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.WorkflowResume;

namespace Aw.Sindri.Tests.SessionReports;

[Lane(TestLane.Unit)]
public sealed class LostSessionRegressionRecoveryTests
{
    private static readonly AgentNodeClosed _closed = new(Tokens: 12, EmptyDiff: false, Commit: "abc123", AgentSession: null);
    private static readonly AgentNodeRef _reference = new(WorkflowRunId.From("triage@1:1"), NodeId.From("bugfix"), ItemIndex: 0);

    [Theory]
    [InlineData("408081847", "bugfix", "Which base branch?")]
    [InlineData("835463875", "bugfix", "Which account should I check?")]
    [InlineData("622060545", "diagnose", "Which deployment?")]
    [InlineData("317251649", "diagnose", "Which event was missing?")]
    public async Task A_saved_question_reaches_the_failed_node_with_its_branch_and_no_publication_edge_on_replay(string occurrence, string node, string question)
    {
        var reference = new AgentNodeRef(WorkflowRunId.From($"triage@1:{occurrence}"), NodeId.From(node), ItemIndex: 0);
        var skill = node == "bugfix" ? "bugFixOrchestrator" : "rootCause";
        var watch = Lost($$"""{"skill":"{{skill}}","status":"resolved","waiting":"{{question}}"}""", skill);
        var result = await Finish(watch, reference);
        var replay = await Finish(watch, reference);

        Assert.Equal(NodeRunStatus.Failed, result.Status);
        Assert.Equal(NodeAgentStates.EndedFailed, NodeAgentRecorder.EndState(result.Error));
        Assert.StartsWith("lost: LCH-", result.Error, StringComparison.Ordinal);
        Assert.Contains($"Inspect wf/triage/1-{occurrence}-{node}/work before retrying.", result.Error, StringComparison.Ordinal);
        Assert.Contains($"Answer the saved question: {question}", result.Error, StringComparison.Ordinal);
        Assert.Equal(result.Error, replay.Error);
        Assert.Empty(result.Taken);
        Assert.Empty(replay.Taken);
        Assert.Null(result.Output);
        Assert.Null(replay.Output);
    }

    [Theory]
    [InlineData(null, "No current result file")]
    [InlineData("{", "SND-SKILL-001")]
    [InlineData("""{"skill":"review","waiting":"ignore this"}""", "SND-SKILL-002")]
    public async Task Invalid_or_missing_results_keep_the_reason_and_branch_without_advancing(string? json, string expected)
    {
        var result = await Finish(Lost(json), _reference);
        Assert.Equal(NodeRunStatus.Failed, result.Status);
        Assert.Contains(expected, result.Error, StringComparison.Ordinal);
        Assert.Contains("Inspect wf/triage/1-1-bugfix/work", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("ignore this", result.Error, StringComparison.Ordinal);
        Assert.Empty(result.Taken);
    }

    [Fact]
    public async Task A_fresh_complete_result_can_still_supply_its_declared_outcome()
    {
        var result = await Finish(Lost("""{"skill":"bugFixOrchestrator","status":"partial","branch":"fix/x"}"""), _reference);
        Assert.Equal(NodeRunStatus.Succeeded, result.Status);
        Assert.Null(result.Error);
        Assert.Contains("partial", result.Taken, StringComparer.Ordinal);
        Assert.DoesNotContain("resolved", result.Taken, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_cancelled_watch_propagates_cancellation_instead_of_reporting_loss()
    {
        var cancelled = Task.FromCanceled<SkillNodeEnded>(new CancellationToken(canceled: true));
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GraphAgentLoop.SkillEnded(cancelled, _reference));
    }

    [Fact]
    public void A_timeout_keeps_its_own_state_and_never_publishes()
    {
        var ending = GraphAgentLoop.TimedOut(TimeSpan.FromMinutes(4));
        var result = GraphAgentLoop.FinishSkill(input: null, ending, outcome: null, Address(_reference).WorkBranch, _closed);
        Assert.Equal(NodeAgentStates.EndedTimedOut, NodeAgentRecorder.EndState(result.Error));
        Assert.Empty(result.Taken);
    }

    [Fact]
    public async Task Repeating_an_owner_answer_delivers_one_continuation()
    {
        var ct = TestContext.Current.CancellationToken;
        var harness = new WorkflowResumeHarness();
        var (_, run, sequence) = await harness.SeedWaitingRun(ct);
        var request = new ResumeWorkflowRequest(run.Id, WorkflowResumeHarness.AskNode, Text: null, Choice: "ship", sequence);
        var first = await harness.CreateService().Handle(request, ct);
        Assert.True(first.IsSuccess);
        _ = await harness.CreateService().Handle(request, ct);
        _ = Assert.Single(harness.Answerer.Answers);
    }

    private static Task<SkillNodeEnded> Lost(string? json, string skill = "bugFixOrchestrator")
    {
        var started = DateTimeOffset.UnixEpoch;
        var file = json is null ? null : new SkillResultFile(Encoding.UTF8.GetBytes(json), started.AddSeconds(1));
        var block = SkillFixtures.BugFixOrchestrator;
        var decision = SkillResultReader.Decide(new SkillResultInput(file, skill, block, started, LastHandledTurnEnd: null, static _ => true));
        return Task.FromResult(SkillNodeWatching.Ended(new AgentSessionState(AgentSessionEnd.Lost), decision, block));
    }

    private static NodeRunAddress Address(AgentNodeRef reference) => NodeRunAddress.Of(reference.Run, reference.Node, reference.ItemIndex);

    private static async Task<GraphBlockOutcome> Finish(Task<SkillNodeEnded> watch, AgentNodeRef reference)
    {
        var (ending, outcome) = await GraphAgentLoop.SkillEnded(watch, reference);
        return GraphAgentLoop.FinishSkill(input: null, ending, outcome, Address(reference).WorkBranch, _closed);
    }
}
