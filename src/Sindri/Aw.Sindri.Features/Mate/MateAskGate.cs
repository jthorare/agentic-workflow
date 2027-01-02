using System.Collections.Concurrent;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Mate;

/// <summary>Holds recent card-agent questions, serializes writes and wakes waiters when the Mate answers (issue 6109).</summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class MateAskGate(TimeProvider clock) : IDisposable
{
    internal const int Most = 500;
    private static readonly TimeSpan _openFor = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, MateAskView> _kept = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<MateAskView>> _waiters = new(StringComparer.Ordinal);
    private MateMessageId? _floor;

    internal DateTimeOffset Now() => clock.GetUtcNow();
    internal Task WaitLock(CancellationToken cancellationToken) => _lock.WaitAsync(cancellationToken);
    internal void ReleaseLock() => _ = _lock.Release();
    internal MateAskView? Find(MateMessageId id) => _kept.GetValueOrDefault(id.Value);
    internal bool IsTooOld(MateMessageId id) => _floor is { } floor && string.CompareOrdinal(id.Value, floor.Value) <= 0;
    // why: each new ask types a line into the Mate's terminal, so a card waits for its open one; an ignored ask stops counting after a while
    internal bool HasOpen(BoardCardId card) => _kept.Values.Any(a => a.Card == card && IsOpen(a));

    /// <summary>Every open question, newest first, bounded by <see cref="Most"/>.</summary>
    internal MateAskView[] ListOpen() =>
        [.. _kept.Values.Where(IsOpen).OrderByDescending(static a => a.AskedAt).ThenByDescending(static a => a.Id.Value, StringComparer.Ordinal).Take(Most)];

    private bool IsOpen(MateAskView ask) => ask.Answer is null && Now() - ask.AskedAt < _openFor;

    internal void Remove(MateMessageId id) => _ = _kept.TryRemove(id.Value, out _);
    internal Task<MateAskView> Watch(MateMessageId id) => _waiters.GetOrAdd(id.Value, static _ => new TaskCompletionSource<MateAskView>(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    public void Dispose() => _lock.Dispose();

    internal void Keep(MateAskView ask)
    {
        _kept[ask.Id.Value] = ask;
        if (_kept.Count > Most && _kept.TryRemove(_kept.Keys.Order(StringComparer.Ordinal).First(), out var evicted) && !IsTooOld(evicted.Id))
        {
            _floor = evicted.Id;
            _ = _waiters.TryRemove(evicted.Id.Value, out _);
        }
    }

    internal void Publish(MateAskView answered)
    {
        _kept[answered.Id.Value] = answered;
        if (_waiters.TryRemove(answered.Id.Value, out var waiter))
        {
            _ = waiter.TrySetResult(answered);
        }
    }

    internal async ValueTask<MateAskView?> WaitFor(Task<MateAskView> task, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (timeout <= TimeSpan.Zero)
        {
            return null;
        }

        try
        {
            return await task.WaitAsync(timeout, clock, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }
}
