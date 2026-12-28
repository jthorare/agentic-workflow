namespace Aw.Sindri.Core.Billing;

/// <summary>Where a reservation stands: held by a live stream, or aborting (its lease ran out and the stream is being cut, so the slot is still held).</summary>
public enum QuotaReservationState
{
    /// <summary>A stream holds the slot and renews its lease.</summary>
    Held = 1,

    /// <summary>The lease ran out. The caller must abort the upstream stream and then call <see cref="QuotaLedger.Aborted"/>; the slot is held until then.</summary>
    Aborting = 2,
}
