using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>An in-memory <see cref="IFrozenRunBudgets"/>: the first write per run wins, as in the ledger's 'workflow_run.token_budget'.</summary>
public sealed class InMemoryFrozenRunBudgets : IFrozenRunBudgets
{
    private readonly ConcurrentDictionary<string, long> _kept = new(StringComparer.Ordinal);

    public ValueTask<Result<Unit>> Freeze(WorkflowRunId run, long? tokens, CancellationToken cancellationToken)
    {
        if (Fault is { } fault)
        {
            return ValueTask.FromResult<Result<Unit>>(fault);
        }

        _ = _kept.TryAdd(run.Value, tokens ?? 0L);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    public ValueTask<Result<long?>> Frozen(WorkflowRunId run, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<long?>>(Fault is { } fault ? fault : _kept.TryGetValue(run.Value, out var tokens) ? (long?)tokens : null);

    /// <summary>Gets or sets an error both calls answer with (a test makes the store fail); null answers normally.</summary>
    public Error? Fault { get; set; }
}
