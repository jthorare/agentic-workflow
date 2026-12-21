using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>Records what a person did with a decision on its Home row (issue 5251): answered, put off, or asked about.</summary>
/// <param name="ledger">The ledger.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entries.</param>
/// <param name="writer">Writes the same events the collector writes for an answered decision.</param>
/// <param name="scrubber">Scrubs a clarification before it is stored.</param>
/// <param name="clock">When it was done.</param>
internal sealed class DecisionMarks(ILedgerStore ledger, HeldLease held, EventFactory events, HomeRowWriter writer, ITextScrubber scrubber, TimeProvider clock)
{
    /// <summary>The longest a clarification may be.</summary>
    internal const int ClarifyMax = 8000;

    /// <summary>The start of every key of a row's clarifications; the rest is the fixed-width time, so the greatest key is the newest.</summary>
    /// <param name="id">The row.</param>
    /// <returns>The prefix.</returns>
    internal static string ClarifiedKey(HomeRowId id) => $"{EventTypes.HomeDecisionClarified}:{id.Value}:";

    /// <summary>Marks the decision answered on <paramref name="surface"/> and done, by the rule the collector follows (<see cref="HomeDecisionReconcile"/>), so both write the same thing.</summary>
    /// <param name="row">The decision's row.</param>
    /// <param name="surface">The surface that was answered.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>How many events were new, or the failed append's error.</returns>
    internal async ValueTask<Result<int>> Answered(HomeRow row, HomeSurface surface, CancellationToken cancellationToken)
    {
        if (row.State == HomeState.Muted)
        {
            return 0;
        }

        if (held.Current is not { } grant)
        {
            return NoLease();
        }

        // why: mark any other surface on the decision as unread here so single-surface eager marking never clears a row for silence from another source
        var unread = (row.Decision?.Surfaces ?? [])
            .Where(s => !string.Equals(s.Source, surface.Source, StringComparison.Ordinal))
            .Select(static s => new HomeSourceRead(s.Source, Ok: false, "not read here"))
            .ToList();
        var now = clock.GetUtcNow();
        return await writer.Write(HomeDecisionReconcile.Plan([HomeSighting.AnsweredOf(row, surface)], unread, [row], now), new ScheduledRun(grant, now), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Snoozes the row until <paramref name="until"/>.</summary>
    /// <param name="row">The decision's row.</param>
    /// <param name="until">When it comes back.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Nothing, or the failed append's error.</returns>
    internal ValueTask<Result<Unit>> Snoozed(HomeRow row, DateTimeOffset until, CancellationToken cancellationToken) =>
        Append(events.Entry(EventTypes.HomeRowSnoozed, new HomeRowSnoozed(row.Id, row.Version + 1, until, UnlessReplied: false), string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowSnoozed}:{row.Id.Value}:v{row.Version + 1}:{Slot()}")), cancellationToken);

    /// <summary>Keeps a clarification with the decision.</summary>
    /// <param name="row">The decision's row.</param>
    /// <param name="ask">The version of the question it is about.</param>
    /// <param name="text">What the person wants to know; scrubbed and cut to <see cref="ClarifyMax"/> here.</param>
    /// <param name="by">Who asks.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Nothing, or the failed append's error.</returns>
    internal ValueTask<Result<Unit>> Clarified(HomeRow row, string ask, string text, string by, CancellationToken cancellationToken) =>
        Append(events.Entry(EventTypes.HomeDecisionClarified, new HomeDecisionClarified(row.Id, ask, SafeText.CleanBlock(scrubber, text, ClarifyMax), by, clock.GetUtcNow()), ClarifiedKey(row.Id) + Slot()), cancellationToken);

    private string Slot() => clock.GetUtcNow().UtcTicks.ToString("D19", CultureInfo.InvariantCulture);

    private async ValueTask<Result<Unit>> Append(LedgerEntry entry, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return NoLease();
        }

        var appended = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private static Error NoLease() => SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
}
