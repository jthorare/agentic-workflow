using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>A 'run_workflow' wait past one hour: the workflow runs the step's block again, one pass at a time (issue 6979).</summary>
public sealed class RunWorkflowWaitTests
{
    private int _passes;

    private static GraphBlockOutcome Answer(JsonObject output) => new(NodeRunStatus.Succeeded, "{}", output.ToJsonString(), ["out"], Error: null);

    private static GraphBlockOutcome Open(int waitSeconds) => Answer(new JsonObject { ["runId"] = "build@1:7", ["stillOpen"] = true, ["waitSeconds"] = waitSeconds });

    private static readonly GraphBlockOutcome _ended = Answer(new JsonObject { ["runId"] = "build@1:7", ["status"] = "succeeded" });

    [Fact, Trait("Lane", "unit")]
    public async Task A_pass_that_ends_the_wait_is_the_answer()
    {
        var outcome = await RunWorkflowWait.Passes(Open(43200), () => Task.FromResult<GraphBlockOutcome?>(++_passes < 3 ? Open(43200) : _ended));

        Assert.Same(_ended, outcome);
        Assert.Equal(3, _passes);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(600, 0)]
    [InlineData(1800, 2)]
    [InlineData(1801, 3)]
    [InlineData(43200, 71)]
    public async Task A_wait_gives_up_after_the_passes_that_waitSeconds_needs(int waitSeconds, int again)
    {
        var outcome = await RunWorkflowWait.Passes(Open(waitSeconds), () => Task.FromResult<GraphBlockOutcome?>(++_passes < 100 ? Open(waitSeconds) : _ended));

        Assert.Equal(again, _passes);
        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Contains(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"build@1:7 did not end within {waitSeconds} seconds"), outcome.Error, StringComparison.Ordinal);
    }

    // a pass that is cut (the computer slept past the step's limit, Serve restarted) has no answer: it is run again
    [Fact, Trait("Lane", "unit")]
    public async Task A_first_pass_that_is_cut_is_run_again()
    {
        var outcome = await RunWorkflowWait.Passes(first: null, () => Task.FromResult(++_passes < 3 ? null : _ended));

        Assert.Same(_ended, outcome);
        Assert.Equal(3, _passes);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cut_pass_does_not_use_up_the_wait()
    {
        var outcome = await RunWorkflowWait.Passes(Open(1200), () => Task.FromResult(++_passes == 1 ? null : _ended));

        Assert.Same(_ended, outcome);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Five_cut_passes_fail_the_step()
    {
        var outcome = await RunWorkflowWait.Passes(first: null, () => Task.FromResult(++_passes < 100 ? null : _ended));

        Assert.Equal(NodeRunStatus.Failed, outcome.Status);
        Assert.Equal(4, _passes);
    }
}
