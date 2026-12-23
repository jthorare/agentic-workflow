using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Billing;

/// <summary>
/// Durable persistence port for <see cref="QuotaLedger"/> reservations, 60-second heartbeats,
/// crash reconciliation, and atomic BEGIN IMMEDIATE settlement.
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

    /// <summary>Settles a held reservation with its actual micro-USD cost inside BEGIN IMMEDIATE.</summary>
    public Task<bool> SettleAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Releases an <see cref="QuotaReservationState.Aborting"/> reservation after cutting the upstream stream.</summary>
    public Task<bool> AbortedAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Reconciles any <see cref="QuotaReservationState.Held"/> reservations left behind by a crash into <see cref="QuotaReservationState.Aborting"/>.</summary>
    public Task<int> ReconcileOnStartupAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}
