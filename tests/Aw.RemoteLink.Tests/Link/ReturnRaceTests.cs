using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A return or a changed network: the old tunnel is asked, and a new one is dialled beside it. The first that answers stays.</summary>
public sealed class ReturnRaceTests
{
    private const int OldPort = 50001;
    private const int NewPort = 50002;

    [Fact, Trait("Lane", "unit")]
    public async Task Dead_tunnel_after_a_return_dials_within_1_5_s()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;

        await f.Clock.Step(LinkRules.ReturnPatience - TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, f.Transport.Opens);
        await f.Clock.Step(TimeSpan.FromMilliseconds(1));
        await Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.True(old.Cancelled);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Live_tunnel_after_a_return_keeps_it()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;

        old.Answers();
        await Eventually(() => f.Link.State == LinkState.Connected(OldPort));
        await f.Clock.Step(LinkRules.ReturnPatience);

        Assert.Equal(1, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Loser_of_the_race_is_closed_when_the_old_tunnel_answers_during_the_dial()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        f.Rig.Gate.PauseAt(FakeStep.Forward, skip: 1);
        await f.Clock.Step(LinkRules.ReturnPatience);
        await f.Rig.Gate.Reached(FakeStep.Forward);

        old.Answers();
        await Eventually(() => f.Link.State == LinkState.Connected(OldPort));
        await Eventually(() => f.Transport.SessionsDisposed == 1);

        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Loser_of_the_race_is_closed_when_it_answers_late()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        f.Http.IgnoresCancellation = true;
        f.Rig.Gate.PauseAt(FakeStep.HttpCheckInFlight, skip: 1);
        await f.Clock.Step(LinkRules.ReturnPatience);
        await f.Rig.Gate.Reached(FakeStep.HttpCheckInFlight);

        old.Answers();
        // The winner is told while the loser still waits for its answer.
        await Eventually(() => f.Link.State == LinkState.Connected(OldPort));
        Assert.Equal(0, f.Transport.SessionsDisposed);
        f.Rig.Gate.Release(FakeStep.HttpCheckInFlight);
        await Eventually(() => f.Transport.SessionsDisposed == 1);

        OneTunnel(f);
        Assert.Equal(1, Connected(f, after: LinkPhase.CheckingLink));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dial_that_fails_leaves_the_old_tunnel_when_that_answers()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Unreachable, "no route"));
        await f.Clock.Step(LinkRules.ReturnPatience);
        await Eventually(() => f.Transport.Opens == 2);

        old.Answers();
        await Eventually(() => f.Link.State == LinkState.Connected(OldPort));

        Assert.DoesNotContain(LinkPhase.Reconnecting, f.Phases);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_dial_that_failed_before_the_old_tunnel_did_is_followed_by_one_without_a_wait()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Unreachable, "no route"));
        await f.Clock.Step(LinkRules.ReturnPatience);
        await Eventually(() => f.Transport.Opens == 2);

        old.Silent();
        await Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(3, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_old_tunnel_that_fails_at_once_is_dialled_again_without_a_wait()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;

        old.Silent();
        await Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(2, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_is_found_dead_at_the_return_is_dialled_again_without_a_wait()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = f.Link.Suspend();
        _ = f.Http.Hang(OldPort);
        _ = f.Link.Resume();

        f.Transport.Drop();
        await Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_return_while_the_link_waits_to_try_again_ends_the_wait()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Attempt == 5);
        await f.Clock.Armed();
        var opens = f.Transport.Opens;

        _ = f.Link.Suspend();
        f.Machine.Reachable = true;
        _ = f.Link.Resume();
        await Eventually(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(opens + 1, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_network_dials_within_1_5_s_and_a_tap_waits_for_the_winner()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        var old = f.Http.Hang(OldPort);

        var now = f.Link.NetworkChanged();
        Assert.Equal(LinkPhase.CheckingLink, now.Phase);
        await old.Asked;
        await f.Clock.Step(LinkRules.ReturnPatience);
        await Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(1, Connected(f, after: LinkPhase.CheckingLink));
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Network_change_while_locked_dials_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = f.Link.Suspend();

        var asked = f.Http.Calls.Count;

        _ = f.Link.NetworkChanged();
        await f.Clock.Step(LinkRules.ProbeEvery);
        await Task.Delay(100, LinkFixture.Ct);
        Assert.Equal(1, f.Transport.Opens);
        Assert.Equal(asked, f.Http.Calls.Count);

        _ = await f.Link.Disconnect();
        var idle = f.Link.NetworkChanged();
        await Task.Delay(100, LinkFixture.Ct);

        Assert.Equal(LinkState.Idle, idle);
        Assert.Equal(1, f.Transport.Opens);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(FakeStep.Open)]
    [InlineData(FakeStep.Forward)]
    [InlineData(FakeStep.HttpCheck)]
    public async Task A_lock_in_the_middle_of_the_race_closes_both(FakeStep at)
    {
        var (f, old) = await Returned();
        f.Rig.Gate.PauseAt(at, skip: 1);
        await f.Clock.Step(LinkRules.ReturnPatience);
        await f.Rig.Gate.Reached(at);

        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();

        Assert.True(old.Cancelled);
        Assert.Equal(LinkState.Idle, f.Link.State);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
        Assert.Equal(f.Transport.ForwardsOpened, f.Transport.ForwardsDisposed);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Another_install_still_stops(bool theDialFindsIt)
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        var sent = f.Http.CredentialsSeen.Count;
        if (theDialFindsIt)
        {
            f.Machine.Install = FakeComputer.OtherInstall;
            await f.Clock.Step(LinkRules.ReturnPatience);
            await Eventually(() => f.Transport.SessionsDisposed == 1);
            old.Silent();
        }
        else
        {
            f.Rig.Gate.PauseAt(FakeStep.Open);
            await f.Clock.Step(LinkRules.ReturnPatience);
            await f.Rig.Gate.Reached(FakeStep.Open);
            f.Machine.Served = FakeComputer.OtherInstall;
            old.Answers();
        }

        await Eventually(() => f.Link.State.Failure == LinkFailure.ComputerChanged);

        Assert.Equal(sent, f.Http.CredentialsSeen.Count);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_host_key_at_the_return_asks_nothing_and_stops()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        f.Machine.HostKey = f.Machine.HostKey with { Sha256 = "SHA256anotherfingerprintxxxxxxxxxxxxxxxxxxxxxx" };
        await f.Clock.Step(LinkRules.ReturnPatience);
        await Eventually(() => f.Transport.Opens == 2);

        old.Silent();
        await Eventually(() => f.Link.State.Failure == LinkFailure.HostKeyChanged);

        Assert.DoesNotContain(LinkPhase.CheckingHostKey, f.Phases);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_second_dial_signs_in_with_the_key_once_and_sends_no_password_and_no_pair()
    {
        var (f, _) = await Returned();
        await using var link = f.Link;
        var (signIns, pairs) = (f.Transport.SignIns.Count, f.Machine.PairsMinted);

        await f.Clock.Step(LinkRules.ReturnPatience);
        await Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(signIns + 1, f.Transport.SignIns.Count);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.Equal(pairs, f.Machine.PairsMinted);
    }

    private static async Task<(LinkFixture Fixture, FakeHang Old)> Returned()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = f.Link.Suspend();
        var old = f.Http.Hang(OldPort);
        _ = f.Link.Resume();
        await old.Asked;
        return (f, old);
    }

    private static void OneTunnel(LinkFixture f)
    {
        Assert.Equal(1, f.Transport.SessionsOpened - f.Transport.SessionsDisposed);
        Assert.Equal(1, f.Transport.ForwardsOpened - f.Transport.ForwardsDisposed);
    }

    private static int Connected(LinkFixture f, LinkPhase after) =>
        f.Phases.SkipWhile(p => p != after).Count(p => p == LinkPhase.Connected);

    // The keeper runs on its own thread; no clock step is wanted here, so this only waits for it.
    private static async Task Eventually(Func<bool> done)
    {
        for (var waited = 0; !done(); waited += 2)
        {
            Assert.True(waited < 5000, "the link didn't get there within 5 s");
            await Task.Delay(2, LinkFixture.Ct);
        }
    }
}
