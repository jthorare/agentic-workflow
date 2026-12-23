using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.ListReviews;

/// <summary>
/// Tells the app that the stored CI behind the Reviews list changed (#5996): it appends 'review.ci.changed', and the app reads the list again after it. It is skipped when this process holds no lease,
/// and a failed append is ignored: the summaries are stored, and the next list shows them.
/// </summary>
/// <param name="held">The lease the event is fenced by.</param>
/// <param name="ledger">Appends the event.</param>
/// <param name="events">Builds the entry.</param>
/// <param name="clock">The time.</param>
internal sealed class ReviewCiSignal(HeldLease held, ILedgerStore ledger, EventFactory events, TimeProvider clock)
{
    /// <summary>Appends the event.</summary>
    /// <param name="pulls">How many PRs have a new or changed summary; 0 appends nothing.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>A task that ends when the event is recorded or skipped.</returns>
    internal async ValueTask Changed(int pulls, CancellationToken cancellationToken)
    {
        if (pulls == 0 || held.Current is not { } grant)
        {
            return;
        }

        var at = clock.GetUtcNow();
        var entry = events.Entry(EventTypes.ReviewCiChanged, new ReviewCiChanged(pulls, at), string.Create(CultureInfo.InvariantCulture, $"{EventTypes.ReviewCiChanged}:{at.UtcTicks}"));
        _ = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
    }
}
