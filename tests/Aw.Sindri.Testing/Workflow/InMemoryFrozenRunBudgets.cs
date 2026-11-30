using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Testing.Workflow;

/// <summary>
/// An in-memory <see cref="IFrozenRunBudgets"/>: the first write per run wins, as in the ledger's 'workflow_run.token_budget'. The budget is a column of the run's row there,
/// so a write for a run that has no row keeps nothing and still succeeds; this fake asks <paramref name="runs"/> whether the row exists to do the same (#4601).
/// </summary>
/// <param name="runs">The runs that have a row.</param>
public sealed class InMemoryFrozenRunBudgets(IWorkflowRunStore runs) : IFrozenRunBudgets
{
    private readonly ConcurrentDictionary<string, long> _kept = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public async ValueTask<Result<Unit>> Freeze(WorkflowRunId run, long? tokens, CancellationToken cancellationToken)
    {
        if (Fault is { } fault)
        {
            return fault;
        }

        if ((await runs.Get(run, cancellationToken).ConfigureAwait(false)).IsSuccess)
        {
            _ = _kept.TryAdd(run.Value, tokens ?? 0L);
        }

        return Unit.Value;
    }

    /// <inheritdoc/>
    public ValueTask<Result<long?>> Frozen(WorkflowRunId run, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<long?>>(Fault is { } fault ? fault : _kept.TryGetValue(run.Value, out var tokens) ? (long?)tokens : null);

    /// <summary>Gets or sets an error both calls answer with (a test makes the store fail); null answers normally.</summary>
    public Error? Fault { get; set; }
}
