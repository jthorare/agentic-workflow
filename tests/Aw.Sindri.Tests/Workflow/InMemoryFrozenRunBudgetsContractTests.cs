using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Testing.Workflow;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workflow;

/// <summary>The in-memory kept-budget fake against the contract the SQLite store honours (#4601).</summary>
[Lane(TestLane.Unit)]
public sealed class InMemoryFrozenRunBudgetsContractTests : FrozenRunBudgetsContract
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly InMemoryWorkflowRunStore _runs;

    public InMemoryFrozenRunBudgetsContractTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
    }

    protected override IFrozenRunBudgets Create() => new InMemoryFrozenRunBudgets(_runs);

    protected override async ValueTask Record() =>
        _ = (await _runs.Insert(new WorkflowRun(Run, WorkflowId.From("WF-00000000000000000000000000000001"), 1, "{\"kind\":\"manual\"}", WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null), TestContext.Current.CancellationToken)).Value;
}
