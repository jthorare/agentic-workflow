using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Launches;

/// <summary>
/// The lost agent that still runs (issue 6385). Its heartbeats stay refused; Sindri only records that they arrive, so a person sees it, and only a
/// person's <see cref="Revive"/> makes the launch live again, within <see cref="LaunchRules.Lease"/> of the loss and while its item has no later launch.
/// A workflow step's launch is left alone: its run has already acted on the loss.
/// </summary>
/// <param name="files">The retired secret hashes.</param>
/// <param name="liveness">The heartbeats.</param>
/// <param name="views">The launches.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the events.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="clock">The time.</param>
public sealed class LaunchRevival(ILaunchFiles files, LaunchLiveness liveness, ILaunchViews views, HeldLease held, ILedgerStore ledger,
    EventFactory events, TimeProvider clock)
{
    /// <summary>Notes a refused heartbeat: when its secret is a lost launch's, 'launch.returned' is recorded once.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="secret">The secret the heartbeat carried.</param>
    /// <param name="cancellationToken">Cancels the reads and the append.</param>
    /// <returns>A task that ends when the fact is recorded; a failure to record is tried again at the next heartbeat.</returns>
    public async ValueTask Refused(LaunchId launch, LaunchSecret secret, CancellationToken cancellationToken)
    {
        using var turn = await liveness.Sessions.Turn(launch, cancellationToken).ConfigureAwait(false);
        if (!files.VerifyRetired(launch, secret) || await Lost(launch, cancellationToken).ConfigureAwait(false) is not { } row
            || (await Reclaimable(row, cancellationToken).ConfigureAwait(false)).IsError || !liveness.Return(launch, clock.GetUtcNow()))
        {
            return;
        }

        if ((await Report(row, running: true, cancellationToken).ConfigureAwait(false)).IsError)
        {
            liveness.Left(launch);
        }
    }

    /// <summary>Takes back the returned launches whose heartbeats stopped again, the ones an earlier serve showed included.</summary>
    /// <param name="shown">The Needs you rows.</param>
    /// <param name="cancellationToken">Cancels the reads and the appends.</param>
    /// <returns>A task that ends when they are recorded.</returns>
    public async ValueTask SweepSilent(IViewReader shown, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shown);
        await Remember(shown, cancellationToken).ConfigureAwait(false);
        foreach (var launch in liveness.ReturnedSilent(clock.GetUtcNow(), LaunchRules.LostAfter))
        {
            // why: one that is no longer lost is forgotten too, or its next loss would not be its first return
            if (await Lost(launch, cancellationToken).ConfigureAwait(false) is not { } row
                || (await Report(row, running: false, cancellationToken).ConfigureAwait(false)).IsSuccess)
            {
                liveness.Left(launch);
            }
        }
    }

    /// <summary>Makes a returned launch live again, on a person's word.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="cancellationToken">Cancels the reads and the append.</param>
    /// <returns>The sequence of 'launch.revived', or why the launch can't come back.</returns>
    public async ValueTask<Result<long>> Revive(LaunchId launch, CancellationToken cancellationToken)
    {
        using var turn = await liveness.Sessions.Turn(launch, cancellationToken).ConfigureAwait(false);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var row = await Lost(launch, cancellationToken).ConfigureAwait(false);
        if (row is null || liveness.ReturnedAt(launch) is not { } at || clock.GetUtcNow() - at >= LaunchRules.LostAfter)
        {
            return SindriErrors.InvalidInput.With("this launch is not a lost agent that reports again, so there is nothing to bring back");
        }

        var allowed = await Reclaimable(row, cancellationToken).ConfigureAwait(false);
        if (allowed.IsError)
        {
            return allowed.Error;
        }

        var count = await Revivals(ledger, launch, cancellationToken).ConfigureAwait(false);
        if (count.IsError || !files.Restore(launch))
        {
            return count.IsError ? count.Error : SindriErrors.InvalidInput.With("the launch's secret is gone, so it can't come back");
        }

        var entry = events.Entry(EventTypes.LaunchRevived, new LaunchRevived(launch, row.Item), RevivedKey(launch, count.Value + 1), row.Item.Value);
        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            files.Retire(launch);
            return appended.Error;
        }

        liveness.Left(launch);
        liveness.Beat(launch, clock.GetUtcNow());
        return appended.Value.Sequence;
    }

    /// <summary>The key of a launch's 'session.ended': a revived launch ends again under a new one, or the ledger would take the second end for the first.</summary>
    internal static async ValueTask<Result<string>> EndKey(ILedgerStore ledger, LaunchId launch, CancellationToken cancellationToken)
    {
        var count = await Revivals(ledger, launch, cancellationToken).ConfigureAwait(false);
        var key = $"{EventTypes.SessionEnded}:{launch.Value}";
        return count.IsError ? count.Error : Results.Success(count.Value == 0 ? key : string.Create(CultureInfo.InvariantCulture, $"{key}:{count.Value}"));
    }

    private static string RevivedKey(LaunchId launch, int n) => string.Create(CultureInfo.InvariantCulture, $"{EventTypes.LaunchRevived}:{launch.Value}:{n}");

    private static async ValueTask<Result<int>> Revivals(ILedgerStore ledger, LaunchId launch, CancellationToken cancellationToken)
    {
        for (var n = 0; ; n++)
        {
            var found = await ledger.ByKey(RevivedKey(launch, n + 1), cancellationToken).ConfigureAwait(false);
            if (found.IsError || found.Value is null)
            {
                return found.IsError ? found.Error : Results.Success(n);
            }
        }
    }

    // why: after a restart only the row says that a launch was shown; it gets one silence window to report before the row goes
    private async ValueTask Remember(IViewReader shown, CancellationToken cancellationToken)
    {
        var rows = await shown.List<NeedsYouRowRecord>(ViewNames.NeedsYou, cancellationToken).ConfigureAwait(false);
        foreach (var record in rows.IsError ? [] : rows.Value)
        {
            var id = record.Row.Id.Value;
            if (id.StartsWith(NeedsYouRowIds.AgentBackPrefix, StringComparison.Ordinal)
                && LaunchId.TryParse(id[NeedsYouRowIds.AgentBackPrefix.Length..], provider: null, out var launch) && liveness.ReturnedAt(launch) is null)
            {
                _ = liveness.Return(launch, clock.GetUtcNow());
            }
        }
    }

    private async ValueTask<Result<Unit>> Reclaimable(LaunchRow row, CancellationToken cancellationToken)
    {
        // why: only a row that Lost returned reaches here, and it has an end
        if (clock.GetUtcNow() - row.Ended!.At >= LaunchRules.Lease)
        {
            return SindriErrors.InvalidInput.With("this agent was lost too long ago to bring back (fix: open the item again)");
        }

        var all = await views.ForItem(row.Item, cancellationToken).ConfigureAwait(false);
        if (all.IsError)
        {
            return all.Error;
        }

        var later = all.Value.FirstOrDefault(other => other.Id != row.Id && other.Mode != LaunchMode.Attach && other.State != LaunchState.Failed && other.RequestedAt >= row.RequestedAt);
        return later is null
            ? Unit.Value
            : SindriErrors.InvalidInput.With($"this item has a later launch ({later.Id.Value}), so the lost agent stays ended");
    }

    private async ValueTask<LaunchRow?> Lost(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await views.Get(launch, cancellationToken).ConfigureAwait(false);
        return row is { IsSuccess: true, Value: { Ended.Reason: SessionEndReason.Lost } lost } && lost.Step == LaunchStep.None ? lost : null;
    }

    private async ValueTask<Result<Unit>> Report(LaunchRow row, bool running, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.LaunchReturned}:{row.Id.Value}:{clock.GetUtcNow().UtcTicks}:{(running ? "running" : "silent")}");
        // why: only a row that Lost returned is reported, and it has an end
        var appended = await ledger.Append(events.Entry(EventTypes.LaunchReturned, new LaunchReturned(row.Id, row.Item, running, row.Target, TimeZoneInfo.ConvertTime(row.Ended!.At + LaunchRules.Lease, clock.LocalTimeZone)), key, row.Item.Value), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
