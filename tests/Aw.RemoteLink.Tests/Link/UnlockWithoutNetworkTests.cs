using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A link that could reach nothing at the unlock goes on trying, and a return or a changed network ends its wait.</summary>
public sealed class UnlockWithoutNetworkTests
{
    private static readonly TimeSpan _justShort = LinkRules.DialGap - TimeSpan.FromMilliseconds(1);

    [Fact, Trait("Lane", "unit")]
    public async Task A_network_that_comes_after_the_unlock_connects_without_pairing_or_password()
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;
        var phases = f.Phases.Count;

        f.Machine.Reachable = true;
        _ = f.Link.NetworkChanged();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(1, f.Machine.PairsMinted);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.DoesNotContain(LinkPhase.Pairing, f.Phases.Skip(phases));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Leaving_and_coming_back_after_an_unreachable_dial_connects()
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;

        _ = f.Link.Suspend();
        f.Machine.Reachable = true;
        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_change_while_the_dial_of_the_unlock_hangs_dials_again_2_s_after_that_dial_began()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        f.Machine.Reachable = false;
        var opens = f.Transport.Opens;
        f.Rig.Gate.PauseAt(FakeStep.Open, skip: opens, once: true);
        _ = f.Link.Resume();
        await f.Rig.Gate.Reached(FakeStep.Open).WaitAsync(LinkFixture.Ct);

        _ = f.Link.NetworkChanged();
        f.Rig.Gate.Release(FakeStep.Open);
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        // The keeper's next try and the dial that the change asked for both wait out the whole gap.
        TimeSpan[] gaps = [LinkRules.DialGap, LinkRules.DialGap];
        await LinkFixture.Eventually(() => f.Clock.Waiting.SequenceEqual(gaps));
        f.Machine.Reachable = true;
        await f.Clock.Step(_justShort);
        Assert.Equal(gaps, f.Clock.Waiting);
        Assert.Equal(opens + 1, f.Transport.Opens);
        f.Clock.Advance(TimeSpan.FromMilliseconds(1));

        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_change_while_a_connect_that_the_person_asked_for_hangs_is_not_lost()
    {
        var f = new LinkFixture();
        await f.Known();
        _ = await f.Connect();
        _ = await f.Link.Disconnect();
        await using var link = f.Link;
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Unreachable, "no network"));
        f.Rig.Gate.PauseAt(FakeStep.Open, skip: f.Transport.Opens, once: true);
        var connect = f.Link.Connect(LinkFixture.Ct);
        await f.Rig.Gate.Reached(FakeStep.Open).WaitAsync(LinkFixture.Ct);

        _ = f.Link.NetworkChanged();
        f.Rig.Gate.Release(FakeStep.Open);
        Assert.Equal(LinkFailure.Unreachable, LinkFixture.Unwrap(await connect).Failure);

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(35)]
    public async Task A_computer_that_stays_unreachable_is_dialled_at_most_30_times_a_minute(int everyTicks)
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;
        var opens = f.Transport.Opens;

        for (var tick = 0; tick < 600; tick++) // ticks of 100 ms
        {
            f.Clock.Advance(TimeSpan.FromMilliseconds(100));
            if (tick % everyTicks == 0)
            {
                _ = f.Link.NetworkChanged();
            }

            await f.Turned();
            await f.Clock.Armed();   // the link has done what it could and waits on the clock
        }

        Assert.InRange(f.Transport.Opens - opens, 6, 30);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_dials_after_the_app_left_during_the_wait_or_while_it_is_off_the_screen()
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;
        var opens = f.Transport.Opens;
        _ = f.Link.NetworkChanged();
        // The keeper's try and the dial of the unlock both wait out the gap.
        await LinkFixture.Eventually(() => f.Clock.Waiting.SequenceEqual([LinkRules.DialGap, LinkRules.DialGap]));

        _ = f.Link.Suspend();
        var tried = f.NextTry();
        f.Clock.Advance(LinkRules.DialGap);
        await tried;
        _ = f.Link.NetworkChanged();
        f.Clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(opens, f.Transport.Opens);
        Assert.Empty(f.Clock.Waiting);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_disconnect_during_the_wait_ends_the_dial()
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;
        var opens = f.Transport.Opens;
        f.Machine.Reachable = true;
        _ = f.Link.NetworkChanged();
        await f.Clock.Armed();

        _ = await f.Link.Disconnect();
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await f.AtRest();

        Assert.Equal(opens, f.Transport.Opens);
        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_tap_during_the_wait_is_not_refused_as_busy()
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;
        _ = f.Link.NetworkChanged();
        await f.Clock.Armed();
        f.Machine.Reachable = true;

        var state = await f.Connect();
        Assert.Equal(LinkPhase.Reconnecting, state.Phase);
        _ = f.Link.DialNow();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LinkFailure.HostKeyChanged)]
    [InlineData(LinkFailure.ComputerChanged)]
    [InlineData(LinkFailure.AccessEnded)]
    public async Task A_changed_network_leaves_a_failure_that_waits_for_the_person(LinkFailure reason)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = await f.Link.Disconnect();
        if (reason == LinkFailure.HostKeyChanged)
        {
            f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);
        }
        else if (reason == LinkFailure.ComputerChanged)
        {
            f.Machine.Install = FakeComputer.OtherInstall;
        }
        else
        {
            f.Http.RevokeAll();
        }

        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Failure == reason);
        var opens = f.Transport.Opens;

        _ = f.Link.NetworkChanged();
        _ = f.Link.Resume();
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await f.AtRest();

        Assert.Equal(reason, f.Link.State.Failure);
        Assert.Equal(opens, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_network_dials_nothing_after_the_pairing_was_removed()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = LinkFixture.Unwrap(await f.Link.RemoveKeyFromComputer(LinkFixture.Ct));
        var opens = f.Transport.Opens;

        _ = f.Link.NetworkChanged();
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await f.AtRest();

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(opens, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_dials_under_the_lock_whatever_the_network_does()
    {
        var f = await UnlockedWithoutNetwork();
        await using var link = f.Link;
        _ = f.Link.NetworkChanged();
        await f.Clock.Armed();
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        var opens = f.Transport.Opens;
        f.Machine.Reachable = true;

        _ = f.Link.NetworkChanged();
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await f.AtRest();

        Assert.Equal(opens, f.Transport.Opens);
        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
    }

    // Connected, locked (the app left and disconnected), then unlocked while the computer can't be reached.
    private static async Task<LinkFixture> UnlockedWithoutNetwork()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        f.Machine.Reachable = false;
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State is { Phase: LinkPhase.Reconnecting, LastTry: LinkFailure.Unreachable });
        return f;
    }
}
