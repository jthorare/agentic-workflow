using Aw.Kernel;
using Aw.Sindri.Ui.Phone.Widgets;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>In-memory <see cref="IWidgetSnapshotStorage"/> fake for unit and contract tests.</summary>
internal sealed class InMemoryWidgetSnapshotStorage : IWidgetSnapshotStorage
{
    private readonly Lock _lock = new();
    private byte[]? _bytes;

    /// <summary>Gets or sets a simulated read failure returned by <see cref="ReadBytesAsync"/>.</summary>
    internal Error? ReadFailure { get; set; }

    /// <summary>Gets or sets an optional hook awaited inside <see cref="WriteBytesAsync"/> for concurrency tests.</summary>
    internal Func<CancellationToken, Task>? OnBeforeWrite { get; set; }

    /// <summary>Returns a copy of the currently stored raw UTF-8 bytes, or null when empty.</summary>
    internal ReadOnlyMemory<byte>? SnapshotBytes()
    {
        lock (_lock)
        {
            return _bytes is null ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>([.. _bytes]);
        }
    }

    /// <summary>Overwrites the stored raw bytes directly (for testing oversized or corrupt read-side payloads).</summary>
    internal void SetRawBytes(ReadOnlySpan<byte> bytes)
    {
        lock (_lock)
        {
            _bytes = bytes.IsEmpty ? null : bytes.ToArray();
        }
    }

    public Task<Result<byte[]?>> ReadBytesAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ReadFailure is { } error)
        {
            return Task.FromResult<Result<byte[]?>>(error);
        }

        lock (_lock)
        {
            byte[]? copy = _bytes is null ? null : [.. _bytes];
            return Task.FromResult<Result<byte[]?>>(copy);
        }
    }

    public async Task<Result<Unit>> WriteBytesAsync(ReadOnlyMemory<byte> utf8Bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OnBeforeWrite is { } hook)
        {
            await hook(cancellationToken);
        }

        lock (_lock)
        {
            _bytes = utf8Bytes.ToArray();
        }

        return Unit.Value;
    }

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
