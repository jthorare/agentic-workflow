using Aw.Kernel;
using Aw.Redaction;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Thread-safe <see cref="IWidgetSnapshotStore"/> implementation over <see cref="IWidgetSnapshotStorage"/> providing <see cref="SemaphoreSlim"/>(1, 1)
/// serialization, monotonic <see cref="WidgetSnapshot.AsOf"/> ordering, <see cref="IRedactor"/> scrubbing, 64 KB read/write bounds, and partial/full wipes.
/// </summary>
public sealed class WidgetSnapshotStore : IWidgetSnapshotStore, IDisposable
{
    private readonly IWidgetSnapshotStorage _storage;
    private readonly IRedactor _redactor;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset? _lastWrittenAsOf;
    private int _disposed;

    /// <summary>Creates a guarded snapshot store over <paramref name="storage"/>.</summary>
    /// <param name="storage">The underlying atomic byte storage.</param>
    /// <param name="redactor">Optional redactor; defaults to <see cref="Redactor.Default"/>.</param>
    public WidgetSnapshotStore(IWidgetSnapshotStorage storage, IRedactor? redactor = null)
    {
        ArgumentNullException.ThrowIfNull(storage);
        _storage = storage;
        _redactor = redactor ?? Redactor.Default;
    }

    /// <inheritdoc />
    public async Task<Result<WidgetSnapshot?>> ReadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Result<bool>> WriteAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var incomingAsOf = snapshot.AsOf.ToUniversalTime();
            var baseline = await ResolveLatestAsOfAsync(cancellationToken).ConfigureAwait(false);
            if (baseline is { } current && incomingAsOf <= current)
            {
                return false;
            }

            var encoded = WidgetSnapshotCodec.Serialize(snapshot, _redactor);
            if (encoded.IsError)
            {
                return encoded.Error;
            }

            var written = await _storage.WriteBytesAsync(encoded.Value, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            _lastWrittenAsOf = incomingAsOf;
            return true;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> WipeAsync(string? computerId = null, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return string.IsNullOrWhiteSpace(computerId)
                ? await DeleteUnlockedAsync(cancellationToken).ConfigureAwait(false)
                : await WipeComputerUnlockedAsync(computerId.Trim(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async Task<Result<Unit>> WipeComputerUnlockedAsync(string computerId, CancellationToken cancellationToken)
    {
        var current = await ReadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        if (current.IsError)
        {
            // Corrupt or oversized file: wipe cleanly rather than leaving stale data behind.
            return await DeleteUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }

        if (current.Value is not { } existing)
        {
            return Unit.Value;
        }

        var remaining = existing.Computers
            .Where(c => !string.Equals(c.ComputerId, computerId, StringComparison.Ordinal))
            .ToList();
        if (remaining.Count == 0)
        {
            return await DeleteUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }

        var rebuilt = WidgetSnapshot.Build(existing.AsOf, remaining, _redactor);
        var encoded = WidgetSnapshotCodec.Serialize(rebuilt, _redactor);
        if (encoded.IsError)
        {
            return encoded.Error;
        }

        var written = await _storage.WriteBytesAsync(encoded.Value, cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess)
        {
            _lastWrittenAsOf = rebuilt.AsOf;
        }

        return written;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _gate.Dispose();
        }
    }

    private async Task<DateTimeOffset?> ResolveLatestAsOfAsync(CancellationToken cancellationToken)
    {
        if (_lastWrittenAsOf is { } cached)
        {
            return cached;
        }

        var existing = await ReadUnlockedAsync(cancellationToken).ConfigureAwait(false);
        if (existing.IsSuccess && existing.Value is { } loaded)
        {
            _lastWrittenAsOf = loaded.AsOf.ToUniversalTime();
            return _lastWrittenAsOf;
        }

        return null;
    }

    private async Task<Result<WidgetSnapshot?>> ReadUnlockedAsync(CancellationToken cancellationToken)
    {
        var raw = await _storage.ReadBytesAsync(cancellationToken).ConfigureAwait(false);
        if (raw.IsError)
        {
            return raw.Error;
        }

        if (raw.Value is null)
        {
            return (WidgetSnapshot?)null;
        }

        var parsed = WidgetSnapshotCodec.Deserialize(raw.Value);
        if (parsed.IsError)
        {
            return parsed.Error;
        }

        _lastWrittenAsOf = parsed.Value.AsOf.ToUniversalTime();
        return parsed.Value;
    }

    private async Task<Result<Unit>> DeleteUnlockedAsync(CancellationToken cancellationToken)
    {
        var deleted = await _storage.DeleteAsync(cancellationToken).ConfigureAwait(false);
        if (deleted.IsSuccess)
        {
            _lastWrittenAsOf = null;
        }

        return deleted;
    }
}
