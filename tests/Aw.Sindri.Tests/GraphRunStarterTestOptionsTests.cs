using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests;

/// <summary>A test start writes how the test runs ('test_options') on the run row with its mode, so a reload and 'wf test --json' can say how it ran (Workflows page spec §3.2).</summary>
[Lane(TestLane.Unit)]
public sealed class GraphRunStarterTestOptionsTests
{
    private const string Options = "{\"withModel\":true,\"withAgents\":false}";
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("nightly");

    [Fact]
    public async Task A_test_start_stores_its_mode_and_options_on_the_run_row()
    {
        var harness = new SliceHarness();
        _ = await harness.HoldLease();
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var runs = new InMemoryWorkflowRunStore(clock);
        var starter = new GraphRunStarter(runs, new FakeGraphRunLauncher(), new GraphMirror(harness.Store, harness.Held, harness.Events), clock, NullLogger<GraphRunStarter>.Instance);

        var started = (await starter.Start(new GraphStartRequest(_workflow, _slug, Revision: 1, WorkflowRunNumbers.TestFirst, "{\"kind\":\"manual\"}", GraphConcurrency.Unlimited, WorkflowRunMode.Test, TestOptions: Options), TestContext.Current.CancellationToken)).Value;

        var row = (await runs.Get(started.RunId, TestContext.Current.CancellationToken)).Value;
        Assert.Equal(WorkflowRunMode.Test, row.Mode);
        Assert.Equal(Options, row.TestOptions);
    }
}
