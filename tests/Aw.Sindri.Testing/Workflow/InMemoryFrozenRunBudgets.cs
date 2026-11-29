using System.Collections.Concurrent;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>An in-memory <see cref="IFrozenRunBudgets"/>: the first write per run wins, as in the ledger's 'workflow_run.token_budget'.</summary>
public sealed class InMemoryFrozenRunBudgets : IFrozenRunBudgets
{
    private readonly ConcurrentDictionary<string, long> _kept = new(StringComparer.Ordinal);

    public ValueTask Freeze(WorkflowRunId run, long? tokens, CancellationToken cancellationToken)
    {
        _ = _kept.TryAdd(run.Value, tokens ?? 0L);
        return ValueTask.CompletedTask;
    }

    public ValueTask<long?> Frozen(WorkflowRunId run, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_kept.TryGetValue(run.Value, out var tokens) ? (long?)tokens : null);
}
