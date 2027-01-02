using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Billing;

/// <summary>
/// Durable persistence port for the daily cap's reservations, 60-second heartbeats and atomic BEGIN IMMEDIATE settlement.
/// </summary>
public interface IQuotaLedgerStore
{
    /// <summary>Reserves a stream's worst-case cost in micro-USD.</summary>
    public Task<Result<QuotaReservation>> ReserveAsync(
        string run,
        long worstMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Renews a reservation lease (60-second heartbeat).</summary>
    public Task<bool> HeartbeatAsync(
        QuotaReservationId id,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Settles a held reservation and writes its usage in one transaction.</summary>
    public Task<bool> SettleCallAsync(QuotaReservationId id, ProxyCallRecord call, CancellationToken cancellationToken);
}
