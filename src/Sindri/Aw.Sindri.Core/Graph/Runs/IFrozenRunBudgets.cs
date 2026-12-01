using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>
/// The token budget a run started with (#4550). The walk writes it once, when it loads the run's spec, so the run page shows the cap the walk used even after the
/// profile's default changed. The first write wins: a retried load cannot move it.
/// </summary>
public interface IFrozenRunBudgets
{
    /// <summary>Records the run's budget, unless one is already recorded.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tokens">The cap, or null when the run has none.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit when it is recorded (or one already was), or the store's error: the caller must not go on as if it were kept.</returns>
    public ValueTask<Result<Unit>> Freeze(WorkflowRunId run, long? tokens, CancellationToken cancellationToken);

    /// <summary>Reads the budget the run started with.</summary>
    /// <param name="run">The run.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Null when none was recorded (a run from before this existed, or one that has not loaded its spec yet); 0 when the run started with no cap; else the cap. The store's error when it could not be read.</returns>
    public ValueTask<Result<long?>> Frozen(WorkflowRunId run, CancellationToken cancellationToken);
}
