using Aw.Kernel;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>Low-level atomic byte persistence port backing <see cref="WidgetSnapshotStore"/> (e.g. iOS App Group file or in-memory test storage).</summary>
public interface IWidgetSnapshotStorage
{
    /// <summary>Reads the stored snapshot bytes, or null when no snapshot file exists.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The raw bytes or null, or an error.</returns>
    public Task<Result<byte[]?>> ReadBytesAsync(CancellationToken cancellationToken);

    /// <summary>Atomically writes <paramref name="utf8Bytes"/> to storage.</summary>
    /// <param name="utf8Bytes">The validated UTF-8 snapshot payload.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success or a storage error.</returns>
    public Task<Result<Unit>> WriteBytesAsync(ReadOnlyMemory<byte> utf8Bytes, CancellationToken cancellationToken);

    /// <summary>Deletes the snapshot from storage if present.</summary>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>Success or a storage error.</returns>
    public Task<Result<Unit>> DeleteAsync(CancellationToken cancellationToken);
}
