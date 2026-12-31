using Aw.Kernel;
using Aw.Redaction;

namespace Aw.Sindri.Ui.Phone.Widgets;

/// <summary>
/// Thread-safe <see cref="IWidgetSnapshotStore"/> implementation over <see cref="IWidgetSnapshotStorage"/> providing <see cref="SemaphoreSlim"/>(1, 1)
/// serialization, live-storage monotonic <see cref="WidgetSnapshot.AsOf"/> ordering (including across wipes), <see cref="IRedactor"/> scrubbing,
/// 64 KB read/write bounds, and partial/full wipes.
/// </summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal sealed class WidgetSnapshotStore : IWidgetSnapshotStore, IDisposable
#pragma warning restore MA0182
{
    private readonly IWidgetSnapshotStorage _storage;
    private readonly IRedactor _redactor;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _stateLock = new();
    private DateTimeOffset? _highWaterAsOf;
    private int _activeOps;
    private bool _disposed;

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
    public Task<Result<WidgetSnapshot?>> ReadAsync(CancellationToken cancellationToken) =>
        RunGuardedAsync(ReadUnlockedAsync, cancellationToken);

    /// <inheritdoc />
    public Task<Result<bool>> WriteAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return RunGuardedAsync(ct => WriteUnlockedAsync(snapshot, ct), cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result<Unit>> WipeAsync(string? computerId = null, CancellationToken cancellationToken = default) =>
        RunGuardedAsync(
            ct => string.IsNullOrWhiteSpace(computerId)
                ? DeleteUnlockedAsync(ct)
                : WipeComputerUnlockedAsync(computerId.Trim(), ct),
            cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        bool disposeNow;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            disposeNow = _activeOps == 0;
        }

        if (disposeNow)
        {
            _gate.Dispose();
        }
    }

    private async Task<Result<T>> RunGuardedAsync<T>(Func<CancellationToken, Task<Result<T>>> body, CancellationToken cancellationToken)
    {
        if (!TryEnterOp())
        {
            return WidgetSnapshotErrors.Disposed.With(WidgetSnapshotErrors.Disposed.Title);
        }

        var enteredGate = false;
        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            enteredGate = true;
            return await body(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (enteredGate)
            {
                _ = _gate.Release();
            }

            ExitOp();
        }
    }

    private async Task<Result<bool>> WriteUnlockedAsync(WidgetSnapshot snapshot, CancellationToken cancellationToken)
    {
        var incomingAsOf = snapshot.AsOf.ToUniversalTime();
        var live = await ReadLiveAsync(cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        var baseline = MaxTimestamp(_highWaterAsOf, live.Value.Snapshot?.AsOf.ToUniversalTime());
        if (baseline is { } current)
        {
            _highWaterAsOf = current;
            if (incomingAsOf <= current)
            {
                return false;
            }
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

        _highWaterAsOf = incomingAsOf;
        return true;
    }

    private async Task<Result<Unit>> WipeComputerUnlockedAsync(string computerId, CancellationToken cancellationToken)
    {
        var live = await ReadLiveAsync(cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        if (live.Value.IsCorrupt)
        {
            return await DeleteUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }

        if (live.Value.Snapshot is not { } existing)
        {
            return Unit.Value;
        }

        _highWaterAsOf = MaxTimestamp(_highWaterAsOf, existing.AsOf.ToUniversalTime());
        var remaining = existing.Computers
            .Where(c => !string.Equals(c.ComputerId, computerId, StringComparison.Ordinal))
            .ToList();
        if (remaining.Count == 0)
        {
            return await DeleteUnlockedAsync(cancellationToken).ConfigureAwait(false);
        }

        var rebuilt = WidgetSnapshot.Build(existing.AsOf, remaining, _redactor);
        var encoded = WidgetSnapshotCodec.Serialize(rebuilt, _redactor);
        return encoded.IsError
            ? encoded.Error
            : await _storage.WriteBytesAsync(encoded.Value, cancellationToken).ConfigureAwait(false);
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

        _highWaterAsOf = MaxTimestamp(_highWaterAsOf, parsed.Value.AsOf.ToUniversalTime());
        return parsed.Value;
    }

    private async Task<Result<(WidgetSnapshot? Snapshot, bool IsCorrupt)>> ReadLiveAsync(CancellationToken cancellationToken)
    {
        var raw = await _storage.ReadBytesAsync(cancellationToken).ConfigureAwait(false);
        if (raw.IsError)
        {
            return raw.Error;
        }

        if (raw.Value is null)
        {
            return (null, false);
        }

        var parsed = WidgetSnapshotCodec.Deserialize(raw.Value);
        return parsed.IsError
            ? (null, true)
            : (parsed.Value, false);
    }

    private async Task<Result<Unit>> DeleteUnlockedAsync(CancellationToken cancellationToken)
    {
        var live = await ReadLiveAsync(cancellationToken).ConfigureAwait(false);
        if (live.IsSuccess && live.Value.Snapshot is { } existing)
        {
            _highWaterAsOf = MaxTimestamp(_highWaterAsOf, existing.AsOf.ToUniversalTime());
        }

        // Preserve _highWaterAsOf across deletes so queued stale writes cannot resurrect wiped or revoked computer data.
        return await _storage.DeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private bool TryEnterOp()
    {
        lock (_stateLock)
        {
            if (_disposed)
            {
                return false;
            }

            _activeOps++;
            return true;
        }
    }

    private void ExitOp()
    {
        bool disposeNow;
        lock (_stateLock)
        {
            _activeOps--;
            disposeNow = _disposed && _activeOps == 0;
        }

        if (disposeNow)
        {
            _gate.Dispose();
        }
    }

    private static DateTimeOffset? MaxTimestamp(DateTimeOffset? first, DateTimeOffset? second) =>
        first is null ? second : second is null ? first : first >= second ? first : second;
}
