using Aw.Kernel;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>One event being scanned: the lookups, and whether it is after the cursor, so what it opens is offered; every event updates the lookups.</summary>
/// <param name="Recorded">The event.</param>
/// <param name="Index">The scan's lookups and found events.</param>
/// <param name="Events">Reads the payloads.</param>
/// <param name="Wanted">Whether the event is after the cursor.</param>
internal readonly record struct MateScanFold(LedgerEvent Recorded, IMateScanIndex Index, EventFactory Events, bool Wanted)
{
    // why: a payload that can't be read ends the scan, so no progress passes a record nobody classified
    internal Error? With<TPayload>(Action<TPayload, MateScanFold> apply)
    {
        var payload = Events.Payload<TPayload>(Recorded);
        if (payload.IsError)
        {
            return payload.Error;
        }

        apply(payload.Value, this);
        return null;
    }

    internal void Offer(MateEventKind kind, Core.Ids.BoardCardId? card, string? subject = null, string? code = null, (string? By, string? With) closes = default)
    {
        if (Wanted)
        {
            Index.Offer(new MateEvent(Recorded.Sequence, kind, card, subject, code), closes.By, closes.With);
        }
    }
}
