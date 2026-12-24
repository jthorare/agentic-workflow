using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Billing;

/// <summary>A slice of the daily cap held for one stream.</summary>
/// <param name="Id">The reservation id.</param>
/// <param name="Run">The run the stream belongs to.</param>
/// <param name="WorstUsd">The worst-case cost of the stream, in US dollars.</param>
/// <param name="ExpiresAt">When the lease runs out unless a heartbeat renews it.</param>
/// <param name="State">Where it stands.</param>
public sealed record QuotaReservation(QuotaReservationId Id, string Run, decimal WorstUsd, DateTimeOffset ExpiresAt, QuotaReservationState State);
