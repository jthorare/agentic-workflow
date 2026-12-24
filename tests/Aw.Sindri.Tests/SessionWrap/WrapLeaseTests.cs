using Aw.Kernel.Testing;
using Aw.Sindri.Host.Commands.SessionWrap;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.SessionWrap;

/// <summary>The wrap's lease: 30 minutes without an answered heartbeat, counted beat by beat so that a machine that slept is not taken for a control plane that was away.</summary>
[Lane(TestLane.Unit)]
public sealed class WrapLeaseTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    // the beats of 'span', one every 30 s; true as soon as one says the lease ran out
    private bool Beats(WrapLease lease, TimeSpan span, bool answered)
    {
        var expired = false;
        for (var passed = TimeSpan.Zero; passed < span; passed += TimeSpan.FromSeconds(30))
        {
            _clock.Advance(TimeSpan.FromSeconds(30));
            expired |= lease.Expired(answered);
        }

        return expired;
    }

    [Fact]
    public void The_lease_runs_out_after_30_minutes_without_an_answer()
    {
        var lease = new WrapLease(_clock);

        var early = Beats(lease, TimeSpan.FromSeconds((30 * 60) - 30), answered: false);
        var due = Beats(lease, TimeSpan.FromSeconds(30), answered: false);

        Expect.Equal((false, true), (early, due));
    }

    [Fact]
    public void An_answered_heartbeat_starts_the_lease_again()
    {
        var lease = new WrapLease(_clock);
        _ = Beats(lease, TimeSpan.FromMinutes(20), answered: false);

        _ = Beats(lease, TimeSpan.FromSeconds(30), answered: true);

        Expect.True(!Beats(lease, TimeSpan.FromSeconds((30 * 60) - 30), answered: false));
    }

    [Fact]
    public void A_clock_set_back_does_not_make_the_lease_longer()
    {
        var wall = new SetClock { Now = KnownInstants.Epoch };
        var lease = new WrapLease(wall);
        _ = lease.Expired(answered: true);
        wall.Now -= TimeSpan.FromHours(1);
        _ = lease.Expired(answered: false);

        var expired = false;
        for (var beat = 0; beat < 60; beat++)
        {
            wall.Now += TimeSpan.FromSeconds(30);
            expired = lease.Expired(answered: false);
        }

        Expect.True(expired);
    }

    [Theory]
    [InlineData("/s/sessions/L/secret", "/s/sessions/L", true)]
    [InlineData("/s/launches/L.secret", "/s", false)]
    [InlineData(null, "/s", false)]
    public void A_session_whose_secret_lies_in_its_home_is_confined(string? secretFile, string home, bool confined) =>
        Expect.Equal(confined, WrapLease.Confined(secretFile, home));

    [Fact]
    public void A_machine_that_slept_does_not_end_the_agent()
    {
        var lease = new WrapLease(_clock);
        _ = lease.Expired(answered: true);

        _clock.Advance(TimeSpan.FromHours(8));

        Expect.True(!lease.Expired(answered: false));
    }

    // why: FakeTimeProvider only goes forward, and a wall clock can be set back
    private sealed class SetClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
