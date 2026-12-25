using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Tests.WaitForWorkflowRun;

/// <summary>Issue 6358: the wait's answer says how an ended run says it ended, so a run answered "stop" doesn't read as a plain success.</summary>
[Lane(TestLane.Unit)]
public sealed class WaitedRunOutcomeTests
{
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("card-plan-build");
    private static readonly RunOutcome _stopped = new("stopped", "Stopped at Review the plan. Nothing was built.", "person");

    [Fact]
    public void An_ended_run_answers_with_how_it_says_it_ended()
    {
        var answer = WaitForWorkflowRunResponse.Of(Read("succeeded", _stopped), [], after: 0, upTo: 10, waitedSeconds: 1);

        Assert.Equal(("ended", "succeeded", _stopped), (answer.Reason, answer.Status, answer.Outcome));
    }

    [Fact]
    public void An_ended_run_that_says_nothing_has_no_outcome() =>
        Assert.Null(WaitForWorkflowRunResponse.Of(Read("succeeded", outcome: null), [], after: 0, upTo: 10, waitedSeconds: 1).Outcome);

    // why: a 'run_outcome' step may have run before a later step asks; the run has not ended, so it has not said how
    [Fact]
    public void A_run_that_goes_on_has_no_outcome() =>
        Assert.Null(WaitForWorkflowRunResponse.Of(Read("running", _stopped), [], after: 0, upTo: 10, waitedSeconds: 1).Outcome);

    private static GetWorkflowRunResponse Read(string status, RunOutcome? outcome) =>
        new(WorkflowRunId.Of(_slug, 8, 8), _slug, 8, status, Trigger: null, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null, [], new RunTokens(Used: 0, Budget: null))
        {
            Outcome = outcome,
        };
}
