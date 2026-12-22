using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.StopProcess;

/// <summary>
/// Records the stop, then lets go in the order a client can trust: remove control.json and this start's human token while the grant is still held,
/// end the launched sessions first (each end needs the grant), forget the grant (from here ping answers epoch 0), request the shutdown, stop the Temporal worker and then the dev server, and only then
/// release the lease. So no ping answers epoch 0 while control.json exists, no client finds control.json once the lease
/// is free (unless the removal failed: the stop returns that error, and serve removes the record again on its way out),
/// and the next serve, which can take the lease only after the release, never adopts a server that is stopping.
/// Without a lease this process owns no server, so it only shuts down.
/// </summary>
internal sealed partial class StopProcessService(HeldLease held, ILease lease, ILedgerStore ledger, EventFactory events, IShutdown shutdown, ServeRecords records, TemporalRuntime temporal, ILaunchShutdown? launches = null, ILogger<StopProcessService>? log = null)
    : IService<StopProcessRequest, StopProcessResponse>
{
    public async ValueTask<Result<StopProcessResponse>> Handle(StopProcessRequest request, CancellationToken cancellationToken)
    {
        var grant = held.Current;
        if (grant is null)
        {
            shutdown.Request();
            return new StopProcessResponse(0, 0, Sequence: null);
        }

        var entry = events.Entry(EventTypes.ProcessStopped, new ProcessStopped(grant.Holder.Pid, grant.Epoch, request.Reason),
            string.Create(CultureInfo.InvariantCulture, $"{EventTypes.ProcessStopped}:{grant.Epoch}"));
        var recorded = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);

        await EndSessions().ConfigureAwait(false);

        // Past the point of no return: the process is stopping whatever the caller does, so a client that hangs up now
        // must not cancel the removal, the server stop or the release (the lease would stay held until it expires).
        var removed = await records.RemoveEndpoint(grant.Holder.Pid, CancellationToken.None).ConfigureAwait(false);   // while the grant is held
        var tokenRemoved = await records.RemoveToken(CancellationToken.None).ConfigureAwait(false);   // this start's human token, beside it
        held.Clear();         // before the release, so a renewal finishing now can't hold the grant again
        shutdown.Request();   // stops the worker; before the release, so a renewal that runs after it sees a stop, not a lost lease
        var stopped = await temporal.Stop(CancellationToken.None).ConfigureAwait(false);   // the worker, then the server, before the release
        var released = await lease.Release(grant, CancellationToken.None).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error
            : removed.IsError ? removed.Error
            : tokenRemoved.IsError ? tokenRemoved.Error
            : stopped.IsError ? stopped.Error
            : released.IsError ? released.Error
            : new StopProcessResponse(grant.Holder.Pid, grant.Epoch, recorded.Value.Sequence);
    }

    // While the lease is held, or no end can be recorded and the sessions read as live until the silence sweep calls them lost. The worker stops first, so no
    // workflow takes the next node on an end it sees here; the next serve reads the ends.
    private async ValueTask EndSessions()
    {
        if (launches is null)
        {
            return;
        }

        temporal.StopWorker();
        await temporal.WaitForWorker(CancellationToken.None).ConfigureAwait(false);
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            _ = await launches.StopAll(bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // overran: the rest stay live and the next serve's sweep ends the dead ones as lost
        }
        catch (Exception e)   // boundary: the worker is stopped already, so the stop has to go on and release the lease whatever this threw
        {
            if (log is not null)
            {
                EndFailed(log, e.GetType().Name, e.Message);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ending the launched sessions threw {Type}: {Detail}; the stop goes on and the next serve's sweep ends the dead ones as lost")]
    private static partial void EndFailed(ILogger logger, string type, string detail);
}
