using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Reference-counted borrow leases for headless intent calls so UI teardown never severs an active warm tunnel.</summary>
internal sealed partial class LinkSession
{
    private readonly Lock _leaseLock = new();
    private readonly Dictionary<ComputerId, int> _leaseCounts = [];
    private readonly Dictionary<ComputerId, TaskCompletionSource> _leaseDrained = [];
    private readonly Dictionary<ComputerId, int> _drainingCounts = [];
    private int _drainingAllCount;

    /// <summary>
    /// Borrows the warm tunnel for <paramref name="computerId"/> when it is currently <see cref="LinkPhase.Connected"/> and not draining for close.
    /// Disposing the returned lease releases the borrow; null means the caller must dial a one-shot tunnel.
    /// </summary>
    /// <param name="computerId">The saved computer id.</param>
    /// <returns>A live lease, or null when no warm connected tunnel is available.</returns>
    internal IntentLinkLease? TryAcquireIntentLease(string computerId) =>
        ComputerId.Create(computerId) is { IsSuccess: true } id
            ? TryAcquireIntentLease(id.Value)
            : null;

    /// <summary>Borrows the warm tunnel for <paramref name="computerId"/> when it is connected and not draining.</summary>
    /// <param name="computerId">The saved computer id.</param>
    /// <returns>A live lease, or null when no warm connected tunnel is available.</returns>
    internal IntentLinkLease? TryAcquireIntentLease(ComputerId computerId)
    {
        lock (_leaseLock)
        {
            if (_drainingAllCount > 0 || _drainingCounts.ContainsKey(computerId))
            {
                return null;
            }

            var state = StateOf(computerId);
            if (state.Phase != LinkPhase.Connected || state.LocalPort is not { } port)
            {
                return null;
            }

            _leaseCounts[computerId] = _leaseCounts.GetValueOrDefault(computerId) + 1;
            if (!_leaseDrained.ContainsKey(computerId))
            {
                _leaseDrained[computerId] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            return new IntentLinkLease(this, computerId, port);
        }
    }

    /// <summary>Returns the number of active headless intent leases held for <paramref name="computerId"/>.</summary>
    /// <param name="computerId">The computer id.</param>
    /// <returns>Active borrow count.</returns>
    internal int ActiveLeaseCount(ComputerId computerId)
    {
        lock (_leaseLock)
        {
            return _leaseCounts.GetValueOrDefault(computerId);
        }
    }

    internal void ReleaseIntentLease(ComputerId computerId)
    {
        TaskCompletionSource? drained = null;
        lock (_leaseLock)
        {
            if (!_leaseCounts.TryGetValue(computerId, out var count) || count <= 0)
            {
                return;
            }

            if (count == 1)
            {
                _ = _leaseCounts.Remove(computerId);
                _ = _leaseDrained.Remove(computerId, out drained);
            }
            else
            {
                _leaseCounts[computerId] = count - 1;
            }
        }

        _ = drained?.TrySetResult();
    }

    private Task BeginDrain(ComputerId computerId)
    {
        lock (_leaseLock)
        {
            _drainingCounts[computerId] = _drainingCounts.GetValueOrDefault(computerId) + 1;
            return _leaseDrained.TryGetValue(computerId, out var tcs) ? tcs.Task : Task.CompletedTask;
        }
    }

    private void EndDrain(ComputerId computerId)
    {
        lock (_leaseLock)
        {
            if (_drainingCounts.TryGetValue(computerId, out var count) && count > 1)
            {
                _drainingCounts[computerId] = count - 1;
            }
            else
            {
                _ = _drainingCounts.Remove(computerId);
            }
        }
    }

    private Task BeginDrainAll()
    {
        lock (_leaseLock)
        {
            _drainingAllCount++;
            return _leaseDrained.Count == 0
                ? Task.CompletedTask
                : Task.WhenAll(_leaseDrained.Values.Select(static tcs => tcs.Task));
        }
    }

    private void EndDrainAll()
    {
        lock (_leaseLock)
        {
            if (_drainingAllCount > 0)
            {
                _drainingAllCount--;
            }
        }
    }
}
