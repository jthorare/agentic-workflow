using Aw.Kernel;

namespace Aw.Sindri.Core.Ledger;

/// <summary>
/// The ledger (port; factory addendum §17.20): an append-only, idempotent event log. Every write is fenced by the
/// writer's lease grant. SQLite today; a server database later, passing the same contract suite.
/// </summary>
public interface ILedgerStore : IBoardLedger
{
    /// <summary>The most recent event of <paramref name="type"/>, or null.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The event, if any.</returns>
    public ValueTask<Result<LedgerEvent?>> Latest(string type, CancellationToken cancellationToken);

    /// <summary>The schema state of the store against this build, without changing anything.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>Applied and expected migration counts.</returns>
    public ValueTask<Result<SchemaStatus>> Schema(CancellationToken cancellationToken);
}
