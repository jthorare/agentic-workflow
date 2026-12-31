using Aw.Kernel;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>In-memory <see cref="IWidgetSnapshotStorage"/> implementation for unit tests and headless environments without an App Group container.</summary>
public sealed class InMemoryWidgetSnapshotStorage : IWidgetSnapshotStorage
{
    private readonly Lock _lock = new();
    private byte[]? _bytes;

    /// <summary>Returns a copy of the currently stored raw UTF-8 bytes, or null when empty.</summary>
    /// <returns>The raw bytes or null.</returns>
    public ReadOnlyMemory<byte>? SnapshotBytes()
    {
        lock (_lock)
        {
            return _bytes is null ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>([.. _bytes]);
        }
    }

    /// <summary>Overwrites the stored raw bytes directly (useful for testing oversized or corrupt read-side payloads).</summary>
    /// <param name="bytes">The raw bytes to store, or null to clear.</param>
    public void SetRawBytes(ReadOnlySpan<byte> bytes)
    {
        lock (_lock)
        {
            _bytes = bytes.IsEmpty ? null : bytes.ToArray();
        }
    }

    /// <inheritdoc />
    public Task<Result<byte[]?>> ReadBytesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            byte[]? copy = _bytes is null ? null : [.. _bytes];
            return Task.FromResult<Result<byte[]?>>(copy);
        }
    }

    /// <inheritdoc />
    public Task<Result<Unit>> WriteBytesAsync(ReadOnlyMemory<byte> utf8Bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            _bytes = utf8Bytes.ToArray();
        }

        return Task.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc />
    public Task<Result<Unit>> DeleteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            _bytes = null;
        }

        return Task.FromResult<Result<Unit>>(Unit.Value);
    }
}
