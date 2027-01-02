using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The projector's status: GET /status 'views', the doctor line and the health (API spec §2.2, §2.3).</summary>
/// <param name="Cursor">The last ledger sequence the views include.</param>
/// <param name="LedgerHead">The ledger's head as the projector last saw it.</param>
/// <param name="ProjectedAt">When the cursor last moved, or null before the first event.</param>
/// <param name="Rebuilding">True while the views are rebuilding.</param>
/// <param name="Stalled">True when the projector stopped on an event, or (with a null <paramref name="StalledAt"/>) couldn't run at all.</param>
/// <param name="StalledAt">The sequence it stopped at, when stalled on an event.</param>
/// <param name="StalledType">That event's type, when stalled on an event; else why it can't run, as 'code: detail' with the failing call's own code (SND-VIEW-001 for views.db, SND-LEDGER-00x for the ledger).</param>
/// <param name="Starting">True from boot until the projector's first publish: not Healthy yet, but not a rebuild either, so commands wait for the first pass. Never serialized (#2053).</param>
public sealed record ViewsStatus(long Cursor, long LedgerHead, DateTimeOffset? ProjectedAt, bool Rebuilding, bool Stalled,
    long? StalledAt, string? StalledType, [property: JsonIgnore] bool Starting = false)
{
    /// <summary>The sentence for stalled or rebuilding views, or null when they are fresh.</summary>
    public string? Text { get; init; }
}
