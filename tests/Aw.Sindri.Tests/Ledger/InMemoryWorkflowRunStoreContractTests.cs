using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Ledger;

[Lane(TestLane.Unit)]
public sealed class InMemoryWorkflowRunStoreContractTests : WorkflowRunStoreContract
{
    protected override IWorkflowRunStore Create(TimeProvider clock) => new InMemoryWorkflowRunStore(clock);

    protected override Task SetMaxRuns(IWorkflowRunStore store, WorkflowId workflow, int maxRuns)
    {
        ((InMemoryWorkflowRunStore)store).MaxRuns[workflow] = maxRuns;
        return Task.CompletedTask;
    }

    protected override Task Ask(IWorkflowRunStore store, WorkflowRunId run)
    {
        _ = ((InMemoryWorkflowRunStore)store).Asking.Add(run);
        return Task.CompletedTask;
    }

    protected override Task Answer(IWorkflowRunStore store, WorkflowRunId run)
    {
        _ = ((InMemoryWorkflowRunStore)store).Asking.Remove(run);
        return Task.CompletedTask;
    }
}
