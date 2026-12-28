using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>
/// Records the stop, then lets go in the order a client can trust: remove control.json and this start's human token while the grant is still held,
/// end the launched sessions that this stop ends first (each end needs the grant; issue 6025: the others go on), forget the grant (from here ping answers epoch 0), request the shutdown, stop the Temporal worker and then the dev server, and only then
/// release the lease. So no ping answers epoch 0 while control.json exists, no client finds control.json once the lease
/// is free (unless the removal failed: the stop returns that error, and serve removes the record again on its way out),
/// and the next serve, which can take the lease only after the release, never adopts a server that is stopping.
/// Without a lease this process owns no server, so it only shuts down. In a pause of the writes (issue 7057) it does own one, so the stop does the same;
/// only its record is missing, because nothing can be saved, and a lease that can't be released has run out already.
/// </summary>
internal sealed class StopProcessService(HeldLease held, ILease lease, ILedgerStore ledger, EventFactory events, IShutdown shutdown, ServeRecords records, ServeWork work)
    : IService<StopProcessRequest, StopProcessResponse>
{
    public async ValueTask<Result<StopProcessResponse>> Handle(StopProcessRequest request, CancellationToken cancellationToken)
    {
        var grant = held.Owned;
        if (grant is null)
        {
            shutdown.Request();
            return new StopProcessResponse(0, 0, Sequence: null);
        }

        var recorded = await Record(grant, request.Reason, cancellationToken).ConfigureAwait(false);
        var paused = held.Current?.Epoch != grant.Epoch;   // also a pause that began or ended under the append

        var (left, unconfirmed) = await work.EndSessions(request.Agents).ConfigureAwait(false);

        // Past the point of no return: the process is stopping whatever the caller does, so a client that hangs up now
        // must not cancel the removal, the server stop or the release (the lease would stay held until it expires).
        var removed = await records.RemoveEndpoint(grant.Holder.Pid, CancellationToken.None).ConfigureAwait(false);   // while the grant is held
        var tokenRemoved = await records.RemoveToken(CancellationToken.None).ConfigureAwait(false);   // this start's human token, beside it
        held.Clear();         // before the release, so a renewal finishing now can't hold the grant again
        shutdown.Request();   // stops the worker; before the release, so a renewal that runs after it sees a stop, not a lost lease
        var stopped = await work.StopTemporal(CancellationToken.None).ConfigureAwait(false);   // the worker, then the server, before the release
        var released = await Release(grant, paused).ConfigureAwait(false);
        return recorded.IsError && !paused ? recorded.Error
            : removed.IsError ? removed.Error
            : tokenRemoved.IsError ? tokenRemoved.Error
            : stopped.IsError ? stopped.Error
            : released.IsError ? released.Error
            : new StopProcessResponse(grant.Holder.Pid, grant.Epoch, recorded.IsError ? null : recorded.Value.Sequence) { AgentsLeft = Names(left, running: true), AgentsUnchecked = Names(left, running: false), AgentsUnconfirmed = unconfirmed };
    }

    // Under the grant that stands now: in a pause there is none, and nothing can be saved.
    private async ValueTask<Result<LedgerAppend>> Record(LeaseGrant grant, StopReason reason, CancellationToken cancellationToken)
    {
        if (held.Current is not { } current)
        {
            return SindriErrors.LeasePaused.With("the stop isn't recorded");
        }

        var entry = events.Entry(EventTypes.ProcessStopped, new ProcessStopped(grant.Holder.Pid, grant.Epoch, reason),
            string.Create(CultureInfo.InvariantCulture, $"{EventTypes.ProcessStopped}:{grant.Epoch}"));
        return await ledger.Append(entry, current, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<Unit>> Release(LeaseGrant grant, bool paused)
    {
        var released = await lease.Release(grant, CancellationToken.None).ConfigureAwait(false);
        if (!paused || released.IsSuccess)
        {
            return released;
        }

        // why: the renewer may have taken the lease back under a new epoch while this stop ran; it is still this process's, and reclaiming it says so
        var mine = await lease.Reclaim(grant, CancellationToken.None).ConfigureAwait(false);
        if (mine.IsSuccess)
        {
            _ = await lease.Release(mine.Value, CancellationToken.None).ConfigureAwait(false);
        }

        return Unit.Value;   // another host's by now, or a ledger still locked: the lease ran out, and the next start sees that this process is gone
    }

    private static string[]? Names(IReadOnlyList<(LaunchId Launch, bool Running)> left, bool running) =>
        left.Any(l => l.Running == running) ? [.. left.Where(l => l.Running == running).Select(static l => l.Launch.Value)] : null;
}
