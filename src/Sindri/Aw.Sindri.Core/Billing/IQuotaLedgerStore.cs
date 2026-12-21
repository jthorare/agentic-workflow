using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Billing;

/// <summary>
/// Durable persistence port for <see cref="QuotaLedger"/> reservations, 60-second heartbeats,
/// crash reconciliation, and atomic <c>BEGIN IMMEDIATE</c> settlement.
/// </summary>
public interface IQuotaLedgerStore
{
    /// <summary>Reserves a stream's worst-case cost in micro-USD.</summary>
    Task<Result<QuotaReservation>> ReserveAsync(
        string run,
        long worstMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Renews a reservation lease (60-second heartbeat).</summary>
    Task<bool> HeartbeatAsync(
        QuotaReservationId id,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Settles a held reservation with its actual micro-USD cost inside <c>BEGIN IMMEDIATE</c>.</summary>
    Task<bool> SettleAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Releases an <see cref="QuotaReservationState.Aborting"/> reservation after cutting the upstream stream.</summary>
    Task<bool> AbortedAsync(
        QuotaReservationId id,
        long actualMicroUsd,
        DateTimeOffset now,
        CancellationToken cancellationToken = default);

    /// <summary>Reconciles any <c>Held</c> reservations left behind by a crash into <c>Aborting</c>.</summary>
    Task<int> ReconcileOnStartupAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken = default);
}
