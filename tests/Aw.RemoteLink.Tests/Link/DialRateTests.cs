using System.Globalization;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>How often a link dials while returns and network changes keep coming, on the fake clock.</summary>
public sealed class DialRateTests
{
    private const int Minute = 600; // ticks of 100 ms

    [Theory, Trait("Lane", "unit")]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(35)]
    [InlineData(50)]
    [InlineData(80)]
    public async Task A_network_that_changes_again_and_again_dials_at_most_30_times_a_minute(int everyTicks)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Machine.Reachable = false;
        var opens = f.Transport.Opens;
        f.Transport.Drop();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);

        for (var tick = 0; tick < Minute; tick++)
        {
            if (tick > 0)
            {
                f.Clock.Advance(TimeSpan.FromMilliseconds(100));
            }

            if (tick % everyTicks == 0)
            {
                _ = f.Link.NetworkChanged();
            }

            await f.Turned();
            await f.Clock.Armed();   // the link has done what it could and waits on the clock
        }

        var dials = f.Transport.Opens - opens;
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture, $"a change every {everyTicks / 10.0} s: {dials} dials"));
        Assert.InRange(dials, 6, 30);
        Assert.Equal(LinkPhase.Reconnecting, f.Link.State.Phase);
        f.Machine.Reachable = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_return_after_a_quiet_time_dials_after_1_5_s_and_no_later()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected && f.Transport.Opens == 2);
        await f.Clock.Armed();   // the new link waits for its first probe
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        await f.Clock.Armed();   // that probe is over: the hold below is for the look after the return, not for it
        _ = f.Link.Suspend();
        var old = f.Http.Hang(50002);
        _ = f.Link.Resume();
        await old.Asked;

        await f.Clock.Step(LinkRules.ReturnPatience - TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, f.Transport.Opens);
        await f.Clock.Step(TimeSpan.FromMilliseconds(1));

        await LinkFixture.Eventually(() => f.Transport.Opens == 3);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_return_half_a_second_after_a_dial_began_dials_2_s_after_that_dial()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Attempt == 5); // the fourth try has just dialled, and the link waits 15 s
        await f.Clock.Armed();
        var opens = f.Transport.Opens;
        var half = TimeSpan.FromMilliseconds(500);

        f.Clock.Advance(half);
        _ = f.Link.Suspend();
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Attempt == 1);
        // The one wait is what is left of the gap, so the step below ends none.
        await LinkFixture.Eventually(() => f.Clock.Waiting.SequenceEqual([LinkRules.DialGap - half]));
        await f.Clock.Step(LinkRules.DialGap - half - TimeSpan.FromMilliseconds(1));
        Assert.Equal(opens, f.Transport.Opens);
        f.Clock.Advance(TimeSpan.FromMilliseconds(1));

        await LinkFixture.Eventually(() => f.Transport.Opens == opens + 1);
    }
}
