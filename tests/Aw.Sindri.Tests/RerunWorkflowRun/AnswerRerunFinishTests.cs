using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Tests.RerunWorkflowRun;

/// <summary>The finish of a run asks for the re-run its answer wants: only a run that succeeded, and never failing the finish.</summary>
[Lane(TestLane.Unit)]
public sealed class AnswerRerunFinishTests
{
    private static readonly WorkflowRunId _run = WorkflowRunId.From("nightly@3:12");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(WorkflowRunStatus.Succeeded, 1)]
    [InlineData(WorkflowRunStatus.Failed, 0)]
    [InlineData(WorkflowRunStatus.Cancelled, 0)]
    public async Task Only_a_run_that_succeeded_is_asked_about(WorkflowRunStatus status, int asked)
    {
        var reruns = new Reruns();
        var aftermath = new GraphRunAftermath(new GraphRunItemRepair(repair: null, NullLogger<GraphRunItemRepair>.Instance),
            new GraphRunBoardOutcome(outcomes: null, NullLogger<GraphRunBoardOutcome>.Instance), answers: new GraphRunAnswerRerun(reruns, NullLogger<GraphRunAnswerRerun>.Instance));

        await aftermath.AfterFinish(_run, status, Token);

        Assert.Equal(asked, reruns.Asked.Count);
    }

    [Fact]
    public async Task An_error_or_a_throw_does_not_fail_the_finish()
    {
        var reruns = new Reruns { Fail = SindriErrors.CommandBusy.With("busy") };
        var step = new GraphRunAnswerRerun(reruns, NullLogger<GraphRunAnswerRerun>.Instance);

        await step.AfterSuccess(_run, Token);
        reruns.Throw = new InvalidOperationException("boom");
        await step.AfterSuccess(_run, Token);

        Assert.Equal([_run, _run], reruns.Asked);
    }

    private sealed class Reruns : IAnswerReruns
    {
        internal List<WorkflowRunId> Asked { get; } = [];

        internal Error? Fail { get; set; }

        internal Exception? Throw { get; set; }

        public ValueTask<Result<bool>> Start(WorkflowRunId run, CancellationToken cancellationToken)
        {
            Asked.Add(run);
            return Throw is { } thrown ? throw thrown : ValueTask.FromResult<Result<bool>>(Fail is { } failed ? failed : true);
        }

        public ValueTask<Result<int>> StartEnded(CancellationToken cancellationToken) => ValueTask.FromResult<Result<int>>(0);
    }
}
