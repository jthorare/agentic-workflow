using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Billing;

/// <summary>
/// The daily cap and the reservations against it (Boards PR 10; spec specs/tla/QuotaAndPairing). A stream reserves its worst-case cost
/// before it starts, renews the lease on a heartbeat and settles when it ends. A lease that runs out moves the reservation to
/// <see cref="QuotaReservationState.Aborting"/>, which still holds the slot: it is released only by <see cref="Aborted"/>, after the caller cut
/// the upstream stream. So a stream that is still running always holds a reservation, and spent plus held never passes the cap while each stream stays within its reserved worst case (a cost settled above it is recorded as it was, and the proxy must cut a stream at that amount).
/// The ledger lives in memory and never resets: its creator owns the day boundary, and a restart reopens the cap. A retried <see cref="Reserve"/> holds a second slot, so the caller must not retry it.
/// The caller passes the time on each call, so the ledger has no clock to fake.
/// </summary>
/// <param name="dailyCapUsd">The cap, in US dollars.</param>
/// <param name="leaseTtl">How long a lease lasts without a heartbeat (5 minutes in the profile default).</param>
public sealed class QuotaLedger(decimal dailyCapUsd, TimeSpan leaseTtl)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<QuotaReservationId, QuotaReservation> _held = [];
    private decimal _spent;
    private long _next;

    /// <summary>Gets the cap.</summary>
    public decimal DailyCapUsd { get; } = dailyCapUsd;

    /// <summary>Gets what settled and aborted streams cost.</summary>
    public decimal SpentUsd
    {
        get
        {
            lock (_gate)
            {
                return _spent;
            }
        }
    }

    /// <summary>Gets the worst-case cost of every reservation still held, aborting ones included.</summary>
    public decimal HeldUsd
    {
        get
        {
            lock (_gate)
            {
                return _held.Values.Sum(static r => r.WorstUsd);
            }
        }
    }

    /// <summary>Reserves a stream's worst case.</summary>
    /// <param name="run">The run.</param>
    /// <param name="worstUsd">The worst-case cost, above zero.</param>
    /// <param name="now">The time of the call.</param>
    /// <returns>The reservation, or SND-QUOTA-001 when spent plus held plus this would pass the cap.</returns>
    public Result<QuotaReservation> Reserve(string run, decimal worstUsd, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrEmpty(run);
        if (worstUsd <= 0)
        {
            return SindriErrors.QuotaReservationInvalid.With("A reservation holds an amount above zero.");
        }

        lock (_gate)
        {
            var held = _held.Values.Sum(static r => r.WorstUsd);
            if (_spent + held + worstUsd > DailyCapUsd)
            {
                return SindriErrors.QuotaCapReached.With(string.Create(CultureInfo.InvariantCulture, $"Spent {_spent:0.00} and held {held:0.00} of {DailyCapUsd:0.00} USD; {worstUsd:0.00} more does not fit."));
            }

            var reservation = new QuotaReservation(QuotaReservationId.From(string.Create(CultureInfo.InvariantCulture, $"q{++_next}")), run, worstUsd, now + leaseTtl, QuotaReservationState.Held);
            _held[reservation.Id] = reservation;
            return reservation;
        }
    }

    /// <summary>Renews a lease.</summary>
    /// <param name="id">The reservation id.</param>
    /// <param name="now">The time of the call.</param>
    /// <returns>True when the reservation was held and its lease had not run out. False means the stream must stop: the lease is gone.</returns>
    public bool Heartbeat(QuotaReservationId id, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_held.TryGetValue(id, out var r) || r.State != QuotaReservationState.Held || r.ExpiresAt <= now)
            {
                return false;
            }

            _held[id] = r with { ExpiresAt = now + leaseTtl };
            return true;
        }
    }

    /// <summary>Settles a stream that ended on its own: releases the slot and counts the real cost.</summary>
    /// <param name="id">The reservation id.</param>
    /// <param name="actualUsd">What the stream cost.</param>
    /// <returns>True when a held reservation was settled; false for an unknown or aborting one (use <see cref="Aborted"/>).</returns>
    public bool Settle(QuotaReservationId id, decimal actualUsd) => Release(id, actualUsd, QuotaReservationState.Held);

    /// <summary>Moves every held reservation whose lease ran out to aborting (the slot stays held) and lists every aborting one.</summary>
    /// <param name="now">The time of the call.</param>
    /// <returns>The reservations whose upstream streams the caller must abort, then report with <see cref="Aborted"/>. One whose abort failed or whose sweeper crashed is listed again on the next call until <see cref="Aborted"/> releases it, so the abort must be safe to repeat.</returns>
    public IReadOnlyList<QuotaReservation> Expire(DateTimeOffset now)
    {
        lock (_gate)
        {
            var expired = _held.Values.Where(r => r.State == QuotaReservationState.Held && r.ExpiresAt <= now).ToList();
            foreach (var r in expired)
            {
                _held[r.Id] = r with { State = QuotaReservationState.Aborting };
            }

            return [.. _held.Values.Where(static r => r.State == QuotaReservationState.Aborting)];
        }
    }

    /// <summary>Releases an aborting reservation once its upstream stream is cut.</summary>
    /// <param name="id">The reservation id.</param>
    /// <param name="actualUsd">What the stream cost before the cut.</param>
    /// <returns>True when an aborting reservation was released.</returns>
    public bool Aborted(QuotaReservationId id, decimal actualUsd) => Release(id, actualUsd, QuotaReservationState.Aborting);

    // The real cost is recorded as it was, even above the reserved worst case: spend that happened can't be undone, and the cap check then refuses new reservations sooner. The TLA+ model assumes cost <= worst case.
    private bool Release(QuotaReservationId id, decimal actualUsd, QuotaReservationState from)
    {
        lock (_gate)
        {
            if (!_held.TryGetValue(id, out var r) || r.State != from)
            {
                return false;
            }

            _spent += Math.Max(0m, actualUsd);   // first: an overflow here throws with the slot still held, never frees it unbooked
            _ = _held.Remove(id);
            return true;
        }
    }
}
