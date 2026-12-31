using Aw.Kernel;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Canonical storage port for <see cref="WidgetSnapshot"/> consumed directly by WidgetKit builders and platform adapters. Enforces
/// <see cref="SemaphoreSlim"/> serialization, monotonic AsOf writes, 64 KB read/write caps, <see cref="Redaction.IRedactor"/> scrubbing, and wipe
/// on computer removal or 401 revocation.
/// </summary>
public interface IWidgetSnapshotStore
{
    /// <summary>Reads and validates the current snapshot, or null when none is stored.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The current snapshot, null when absent, or an error on oversized/corrupt payloads.</returns>
    public Task<Result<WidgetSnapshot?>> ReadAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Sanitizes and writes <paramref name="snapshot"/> when its <see cref="WidgetSnapshot.AsOf"/> is strictly newer than the stored snapshot.
    /// </summary>
    /// <param name="snapshot">The candidate snapshot.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when written; false when rejected as stale (AsOf &lt;= current.AsOf); or an error.</returns>
    public Task<Result<bool>> WriteAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>
    /// Wipes stored widget data on computer removal, 401 revocation, or app reset. Passing a <paramref name="computerId"/> removes only that computer and
    /// rebuilds the aggregate summary (or deletes the file if no computers remain); null wipes everything.
    /// </summary>
    /// <param name="computerId">The computer id to remove, or null to wipe all computers.</param>
    /// <param name="cancellationToken">Cancels the wipe.</param>
    /// <returns>Success or a storage error.</returns>
    public Task<Result<Unit>> WipeAsync(string? computerId = null, CancellationToken cancellationToken = default);
}
