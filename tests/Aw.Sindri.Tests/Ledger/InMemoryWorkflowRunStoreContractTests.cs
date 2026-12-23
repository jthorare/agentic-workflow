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

    protected override Task Ask(IWorkflowRunStore store, RunStep step, string? launch)
    {
        ((InMemoryWorkflowRunStore)store).Questions[step] = (launch, Answered: false);
        return Task.CompletedTask;
    }

    protected override Task Answer(IWorkflowRunStore store, RunStep step)
    {
        var questions = ((InMemoryWorkflowRunStore)store).Questions;
        questions[step] = (questions[step].Launch, Answered: true);
        return Task.CompletedTask;
    }

    protected override Task Session(IWorkflowRunStore store, RunStep step, string launch)
    {
        ((InMemoryWorkflowRunStore)store).Sessions[step] = launch;
        return Task.CompletedTask;
    }
}
