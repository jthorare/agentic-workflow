using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.SubmitPullReview;

/// <summary>Appends the 'review.submitted' audit event, keyed by the review's idempotency marker.</summary>
/// <param name="held">The lease this process holds.</param>
/// <param name="ledger">Appends the audit event.</param>
/// <param name="events">Builds the ledger entry.</param>
internal sealed class ReviewSubmittedRecorder(HeldLease held, ILedgerStore ledger, EventFactory events)
{
    internal async ValueTask Record(ReviewSubmitted payload, string marker, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return;
        }

        var entry = events.Entry(EventTypes.ReviewSubmitted, payload, $"{EventTypes.ReviewSubmitted}:{marker}");
        _ = await ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
    }
}
