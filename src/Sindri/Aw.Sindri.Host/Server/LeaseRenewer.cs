using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Lease;

namespace Aw.Sindri.Host.Server;

/// <summary>
/// Renews the host lease every 20 s (§17.22 D2). A lost lease (SND-LEASE-002) stops the process: it must not write under
/// a stale epoch. Any other failure (a busy or unreadable ledger) is logged and retried until the grant expires. A ledger that is still busy
/// then pauses the writes (issue 7057): every 5 s the renewer asks for the lease again, and goes on under a new epoch when nobody took it meanwhile;
/// when another host did, the process stops. It stops renewing once a stop is requested, and a renewal that finishes
/// after a stop cleared the grant, or that the stop cancels in flight, ends quietly: it doesn't bring the grant back, and a release it lost to isn't a loss.
/// </summary>
internal sealed partial class LeaseRenewer(ILease lease, HeldLease held, IShutdown shutdown, IExitCode exit, IEndpointFile endpoints, TimeProvider clock, ILogger<LeaseRenewer> log)
    : BackgroundService
{
    private bool _failing;          // the last renewal failed: the next one comes no later than the grant's end
    private bool _recordIsStale;    // control.json still names the epoch that ran out

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, shutdown.Stopping);
        while (await Tick(stopping.Token).ConfigureAwait(false))
        {
            var goesOn = held.Current is { } grant ? await KeepUp(grant, stopping.Token).ConfigureAwait(false)
                : held.Pause is not { Until: null } pause || await TakeBack(pause.Expired, stopping.Token).ConfigureAwait(false);
            if (!goesOn)
            {
                return;
            }
        }
    }

    /// <summary>Renews the current grant; false when the renewer ends.</summary>
    private async Task<bool> KeepUp(LeaseGrant grant, CancellationToken stopping)
    {
        if (_recordIsStale)
        {
            await RecordEpoch(grant).ConfigureAwait(false);
        }

        var renewed = await Unless(ct => lease.Renew(grant, ct), stopping).ConfigureAwait(false);
        if (renewed is null || stopping.IsCancellationRequested || !ReferenceEquals(held.Current, grant))
        {
            return false;   // a stop cancelled the renewal or cleared the grant while it renewed: not a loss
        }

        _failing = renewed.IsError;
        if (renewed.IsSuccess)
        {
            _ = held.Replace(grant, renewed.Value);
            return true;
        }

        return Failed(grant, renewed.Error);
    }

    /// <summary>What a failed renewal means: try again, pause the writes, or stop.</summary>
    private bool Failed(LeaseGrant grant, Error error)
    {
        var now = clock.GetUtcNow();
        if (Is(error, SindriErrors.LeaseLost))
        {
            return Stop(error);
        }

        if (now < grant.ExpiresAt)
        {
            LogRetry(log, error.Code, error.Message, grant.ExpiresAt);
            return true;
        }

        if (!Is(error, SindriErrors.LedgerUnavailable))
        {
            return Stop(error);   // a schema this build doesn't know: waiting doesn't help
        }

        if (!held.PauseWrites(grant, now))
        {
            return false;   // a stop cleared the grant
        }

        LogPaused(log, error.Code, error.Message, grant.Epoch);
        return true;
    }

    /// <summary>Asks for the lease again after the grant ran out; false when the renewer ends.</summary>
    private async Task<bool> TakeBack(LeaseGrant expired, CancellationToken stopping)
    {
        var taken = await Unless(ct => lease.Reclaim(expired, ct), stopping).ConfigureAwait(false);
        if (taken is null || stopping.IsCancellationRequested)
        {
            return false;   // a person stopped Sindri: it stays stopped
        }

        if (taken.IsError)
        {
            return Is(taken.Error, SindriErrors.LedgerUnavailable) || Stop(taken.Error);
        }

        _failing = false;
        await RecordEpoch(taken.Value).ConfigureAwait(false);   // before the writes open, so a client never finds the old epoch beside the new one for long
        _ = held.ResumeWrites(taken.Value, clock.GetUtcNow());
        LogResumed(log, expired.Epoch, taken.Value.Epoch);
        return true;
    }

    /// <summary>Puts the grant's epoch into control.json: a client takes a record with another epoch for a dead one. A failed write is tried again at the next renewal.</summary>
    private async Task RecordEpoch(LeaseGrant grant)
    {
        var read = await endpoints.Read(CancellationToken.None).ConfigureAwait(false);
        var written = read.IsError ? read.Error
            : read.Value is { } endpoint && endpoint.Pid == grant.Holder.Pid ? await endpoints.Write(endpoint with { Epoch = grant.Epoch }, CancellationToken.None).ConfigureAwait(false)
            : Unit.Value;   // no record yet, or not ours
        _recordIsStale = written.IsError;
        if (written.IsError)
        {
            LogRecord(log, written.Error.Code, written.Error.Message);
        }
    }

    private bool Stop(Error error)
    {
        LogLost(log, error.Code, error.Message);
        held.Clear();
        exit.Set(1);
        shutdown.Request();
        return false;
    }

    private static bool Is(Error error, ErrorDefinition definition) => string.Equals(error.Code, definition.Code, StringComparison.Ordinal);

    /// <summary>Runs a call on the lease; null when a stop cancelled it in flight (a clean end, not a failure).</summary>
    private static async Task<Result<LeaseGrant>?> Unless(Func<CancellationToken, ValueTask<Result<LeaseGrant>>> call, CancellationToken stopping)
    {
        try
        {
            return await call(stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>How long until the next try: 5 s in a pause, 20 s otherwise, and after a failure no later than the grant's end.</summary>
    private TimeSpan Next()
    {
        if (held.IsPaused)
        {
            return LeaseTiming.ReclaimEvery;
        }

        var left = _failing && held.Current is { } grant ? grant.ExpiresAt - clock.GetUtcNow() : LeaseTiming.RenewEvery;
        return left <= TimeSpan.Zero ? TimeSpan.Zero : left < LeaseTiming.RenewEvery ? left : LeaseTiming.RenewEvery;
    }

    /// <summary>Waits for the next try; false once stopping.</summary>
    private async Task<bool> Tick(CancellationToken stopping)
    {
        try
        {
            await Task.Delay(Next(), clock, stopping).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Code} {Detail}; stopping so nothing is written under a stale epoch")]
    private static partial void LogLost(ILogger logger, string code, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; renewing again (the grant lasts until {ExpiresAt:O})")]
    private static partial void LogRetry(ILogger logger, string code, string detail, DateTimeOffset expiresAt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; the grant of epoch {Epoch} ran out, so nothing is saved until the ledger answers again")]
    private static partial void LogPaused(ILogger logger, string code, string detail, long epoch);

    [LoggerMessage(Level = LogLevel.Warning, Message = "nobody took the lease while epoch {Expired} had run out; saving goes on under epoch {Epoch}")]
    private static partial void LogResumed(ILogger logger, long expired, long epoch);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Code} {Detail}; control.json still names the old epoch, trying again at the next renewal")]
    private static partial void LogRecord(ILogger logger, string code, string detail);
}
