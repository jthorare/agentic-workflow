using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;

namespace Aw.Sindri.Core.HomeWrites;

/// <summary>
/// Appends one collector pass's plan as 'home.row.raised', '.changed' and '.cleared' events (home spec §3.1), fenced by the pass's lease grant.
/// Every key carries the pass's slot, so a replayed slot writes nothing twice while the next episode of the same row (a lane at its mark again) is a new event.
/// </summary>
/// <param name="ledger">The ledger.</param>
/// <param name="events">Builds the entries.</param>
public sealed class HomeRowWriter(ILedgerStore ledger, EventFactory events)
{
    /// <summary>Writes <paramref name="plan"/>: raises first, then revives, then changes, then clears. It stops at the first append that fails.</summary>
    /// <param name="plan">The pass's plan.</param>
    /// <param name="run">The pass: its grant and its slot.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>How many events were new, or the failed append's error.</returns>
    public async ValueTask<Result<int>> Write(HomePlan plan, ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(run);
        var slot = run.Slot.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var entries = new List<LedgerEntry>();
        entries.AddRange(plan.Raised.Select(r => events.Entry(EventTypes.HomeRowRaised, new HomeRowRaised(r.Row, r.Edges), $"{EventTypes.HomeRowRaised}:{r.Row.Id.Value}:{slot}")));
        entries.AddRange(plan.Revived.Select(v => events.Entry(EventTypes.HomeRowRevived, new HomeRowRevived(v.Id, v.Version), string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowRevived}:{v.Id.Value}:v{v.Version}"))));
        entries.AddRange(plan.Changed.Select(c => events.Entry(EventTypes.HomeRowChanged, Changed(c), string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowChanged}:{c.Row.Id.Value}:v{c.Row.Version}:{slot}"))));
        entries.AddRange(plan.Cleared.Select(id => events.Entry(EventTypes.HomeRowCleared, new HomeRowCleared(id), $"{EventTypes.HomeRowCleared}:{id.Value}:{slot}")));
        var written = 0;
        foreach (var entry in entries)
        {
            var appended = await ledger.Append(entry, run.Grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }

            written += appended.Value.AlreadyRecorded ? 0 : 1;
        }

        return written;
    }

    /// <summary>Writes one 'home.row.woke' per row of <paramref name="woken"/>. The key is the row's next version, so a row woken twice by the same version writes once.</summary>
    /// <param name="woken">The rows to wake.</param>
    /// <param name="run">The pass: its grant.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>How many events were new, or the failed append's error.</returns>
    public async ValueTask<Result<int>> Wake(IReadOnlyList<HomeWaking> woken, ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(woken);
        ArgumentNullException.ThrowIfNull(run);
        var written = 0;
        foreach (var waking in woken)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowWoke}:{waking.Id.Value}:v{waking.Version}");
            var appended = await ledger.Append(events.Entry(EventTypes.HomeRowWoke, new HomeRowWoke(waking.Id, waking.Version), key), run.Grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }

            written += appended.Value.AlreadyRecorded ? 0 : 1;
        }

        return written;
    }

    // why: a change carries the source's fields only; the rank and blocks list are the ranker's (A1), so they stay null and the view keeps what it has
    private static HomeRowChanged Changed(HomeRaise change) =>
        new(change.Row.Id, change.Row.Version, change.Row.Title, change.Row.Facts, change.Row.WaitsOn, Rank: null, BlocksList: null, change.Row.Links, change.Row.Actions, change.Row.Source, change.Edges);
}
