using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Billing;

namespace Aw.Sindri.Tests.Billing;

/// <summary>The quota reservations (spec specs/tla/QuotaAndPairing): a running stream always holds its slot, and spent plus held never passes the cap.</summary>
[Lane(TestLane.Unit)]
public sealed class QuotaLedgerTests
{
    private static readonly DateTimeOffset _t0 = KnownInstants.Epoch;
    private static readonly TimeSpan _ttl = TimeSpan.FromMinutes(5);

    [Fact]
    public void A_reservation_that_would_pass_the_cap_is_refused_and_one_that_fits_is_held()
    {
        var ledger = new QuotaLedger(2m, _ttl);

        var first = ledger.Reserve("run-1", 1.5m, _t0);
        var second = ledger.Reserve("run-2", 1m, _t0);

        Assert.True(first.IsSuccess);
        Assert.Equal(SindriErrors.QuotaCapReached.Code, second.Error.Code);
        Assert.Equal(1.5m, ledger.HeldUsd);
    }

    [Fact]
    public void Settling_frees_the_slot_and_counts_the_real_cost()
    {
        var ledger = new QuotaLedger(2m, _ttl);
        var held = ledger.Reserve("run-1", 2m, _t0).Value;

        Assert.True(ledger.Settle(held.Id, 0.4m));

        Assert.Equal(0m, ledger.HeldUsd);
        Assert.Equal(0.4m, ledger.SpentUsd);
        Assert.True(ledger.Reserve("run-2", 1.6m, _t0).IsSuccess);
        Assert.False(ledger.Settle(held.Id, 0.4m));
    }

    [Fact]
    public void A_heartbeat_moves_the_lease_so_a_live_stream_is_not_expired()
    {
        var ledger = new QuotaLedger(1m, _ttl);
        var held = ledger.Reserve("run-1", 1m, _t0).Value;

        Assert.True(ledger.Heartbeat(held.Id, _t0.AddMinutes(4)));

        Assert.Empty(ledger.Expire(_t0.AddMinutes(6)));
        _ = Assert.Single(ledger.Expire(_t0.AddMinutes(9)));
    }

    [Fact]
    public void An_expired_lease_keeps_its_slot_until_the_stream_is_aborted()
    {
        var ledger = new QuotaLedger(1m, _ttl);
        var held = ledger.Reserve("run-1", 1m, _t0).Value;

        var aborting = Assert.Single(ledger.Expire(_t0.AddMinutes(5)));

        Assert.Equal(QuotaReservationState.Aborting, aborting.State);
        Assert.Equal(1m, ledger.HeldUsd);
        Assert.Equal(SindriErrors.QuotaCapReached.Code, ledger.Reserve("run-2", 1m, _t0.AddMinutes(5)).Error.Code);
        Assert.False(ledger.Heartbeat(held.Id, _t0.AddMinutes(5)));
        Assert.False(ledger.Settle(held.Id, 0.2m));
        Assert.Equal(held.Id, Assert.Single(ledger.Expire(_t0.AddMinutes(6))).Id);   // still aborting: listed again until Aborted releases it

        Assert.True(ledger.Aborted(held.Id, 0.9m));
        Assert.Equal(0m, ledger.HeldUsd);
        Assert.Equal(0.9m, ledger.SpentUsd);
        Assert.True(ledger.Reserve("run-2", 0.1m, _t0.AddMinutes(6)).IsSuccess);
    }

    [Fact]
    public void A_heartbeat_after_the_lease_ran_out_is_refused_even_before_expire_runs()
    {
        var ledger = new QuotaLedger(1m, _ttl);
        var held = ledger.Reserve("run-1", 1m, _t0).Value;

        Assert.False(ledger.Heartbeat(held.Id, _t0.AddMinutes(5)));
    }

    [Fact]
    public void An_amount_that_is_not_above_zero_is_refused()
        => Assert.Equal(SindriErrors.QuotaReservationInvalid.Code, new QuotaLedger(1m, _ttl).Reserve("run-1", 0m, _t0).Error.Code);

    [Fact]
    public async Task Concurrent_reservations_never_pass_the_cap()
    {
        var ledger = new QuotaLedger(10m, _ttl);

        var results = await Task.WhenAll(Enumerable.Range(0, 64).Select(i => Task.Run(() => ledger.Reserve("run-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), 1m, _t0).IsSuccess, TestContext.Current.CancellationToken)));

        Assert.Equal(10, results.Count(static ok => ok));
        Assert.Equal(10m, ledger.HeldUsd);
    }

    [Fact]
    public void A_cost_above_the_worst_case_is_recorded_and_closes_the_cap_sooner()
    {
        var ledger = new QuotaLedger(2m, _ttl);
        var held = ledger.Reserve("run-1", 1m, _t0).Value;

        Assert.True(ledger.Settle(held.Id, 1.5m));

        Assert.Equal(1.5m, ledger.SpentUsd);
        Assert.Equal(SindriErrors.QuotaCapReached.Code, ledger.Reserve("run-2", 1m, _t0).Error.Code);
    }

    [Fact]
    public void A_negative_settled_cost_never_lowers_the_spend()
    {
        var ledger = new QuotaLedger(1m, _ttl);
        var held = ledger.Reserve("run-1", 0.5m, _t0).Value;

        Assert.True(ledger.Settle(held.Id, -5m));

        Assert.Equal(0m, ledger.SpentUsd);
    }
}
