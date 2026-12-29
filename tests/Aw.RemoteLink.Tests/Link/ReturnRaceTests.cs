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
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        await LinkFixture.Eventually(() => old.Cancelled);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Live_tunnel_after_a_return_keeps_it()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;

        old.Answers();
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(OldPort));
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
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(OldPort));
        await LinkFixture.Eventually(() => f.Transport.SessionsDisposed == 1);

        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Loser_of_the_race_is_closed_when_it_answers_late()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        f.Http.IgnoresCancellation = true;
        f.Rig.Gate.PauseAt(FakeStep.HttpCheckInFlight, skip: 1, once: true);
        await f.Clock.Step(LinkRules.ReturnPatience);
        await f.Rig.Gate.Reached(FakeStep.HttpCheckInFlight);

        old.Answers();
        // The winner is told while the loser still waits for its answer.
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(OldPort));
        Assert.Equal(0, f.Transport.SessionsDisposed);
        f.Rig.Gate.Release(FakeStep.HttpCheckInFlight);
        await LinkFixture.Eventually(() => f.Transport.SessionsDisposed == 1);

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
        await LinkFixture.Eventually(() => f.Transport.Opens == 2);

        old.Answers();
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(OldPort));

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
        await LinkFixture.Eventually(() => f.Transport.Opens == 2);

        old.Silent();
        await f.Until(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(3, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_old_tunnel_that_fails_at_once_is_dialled_again_without_a_wait()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;

        old.Silent();
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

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
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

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
        f.Clock.Advance(LinkRules.DialGap); // the last dial is not just now

        _ = f.Link.Suspend();
        f.Machine.Reachable = true;
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(opens + 1, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_network_dials_within_1_5_s_and_is_connected_once()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        var old = f.Http.Hang(OldPort);

        var now = f.Link.NetworkChanged();
        Assert.Equal(LinkPhase.CheckingLink, now.Phase);
        await old.Asked;
        await f.Clock.Step(LinkRules.ReturnPatience);
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(1, Connected(f, after: LinkPhase.CheckingLink));
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Network_change_while_locked_dials_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await f.Clock.Armed();   // the wait for the next probe, which the step below ends
        _ = f.Link.Suspend();

        var asked = f.Http.Calls.Count;

        _ = f.Link.NetworkChanged();
        f.Clock.Advance(LinkRules.ProbeEvery);
        await f.Turned();
        Assert.Equal(1, f.Transport.Opens);
        Assert.Equal(asked, f.Http.Calls.Count);

        _ = await f.Link.Disconnect();
        var idle = f.Link.NetworkChanged();
        await LinkFixture.Eventually(() => !f.Link.IsDialPending);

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

        await LinkFixture.Eventually(() => old.Cancelled);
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
            await LinkFixture.Eventually(() => f.Transport.SessionsDisposed == 1);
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

        await LinkFixture.Eventually(() => f.Link.State.Failure == LinkFailure.ComputerChanged);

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
        await LinkFixture.Eventually(() => f.Transport.Opens == 2);

        old.Silent();
        await LinkFixture.Eventually(() => f.Link.State.Failure == LinkFailure.HostKeyChanged);

        Assert.DoesNotContain(LinkPhase.CheckingHostKey, f.Phases);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_second_dial_signs_in_with_the_key_once_and_sends_no_password_and_no_pair()
    {
        var (f, _) = await Returned();
        await using var link = f.Link;
        var (signIns, pairs) = (f.Transport.SignIns.Count, f.Machine.PairsMinted);

        await f.Clock.Step(LinkRules.ReturnPatience);
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(signIns + 1, f.Transport.SignIns.Count);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.Equal(pairs, f.Machine.PairsMinted);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Patience_that_runs_out_off_the_screen_dials_at_the_next_return()
    {
        var (f, _) = await Returned();
        await using var link = f.Link;
        _ = f.Link.Suspend();
        await f.Clock.Step(LinkRules.ReturnPatience);
        await f.Turned();
        Assert.Equal(1, f.Transport.Opens);

        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        OneTunnel(f);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_network_during_the_race_replaces_the_dial(bool theDialStillRuns)
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        if (theDialStillRuns)
        {
            f.Rig.Gate.PauseAt(FakeStep.Forward, skip: 1, once: true);
            await f.Clock.Step(LinkRules.ReturnPatience);
            await f.Rig.Gate.Reached(FakeStep.Forward);
        }
        else
        {
            f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Unreachable, "no route"));
            await f.Clock.Step(LinkRules.ReturnPatience);
            await LinkFixture.Eventually(() => f.Transport.Opens == 2);
        }

        _ = f.Link.NetworkChanged();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        await LinkFixture.Eventually(() => old.Cancelled);
        Assert.Equal(3, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_network_during_a_reconnect_dial_dials_again_and_counts_the_tries_anew()
    {
        var (f, dialling) = await Reconnecting();
        await using var link = f.Link;

        f.Machine.Reachable = true;
        _ = f.Link.NetworkChanged();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(dialling + 1, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_network_that_keeps_changing_neither_uses_up_the_tries_nor_dials_more_than_30_times_a_minute()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        var opens = f.Transport.Opens;

        for (var tick = 0; tick < 600; tick++)
        {
            _ = f.Link.NetworkChanged();
            await f.Turned();
            await f.Clock.Armed();   // the link has done what it could and waits on the clock
            f.Clock.Advance(TimeSpan.FromMilliseconds(100));
        }

        Assert.Equal(LinkPhase.Reconnecting, f.Link.State.Phase);
        Assert.InRange(f.Transport.Opens - opens, 10, 31);
        f.Machine.Reachable = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_new_tunnel_from_before_the_latest_change_is_not_shown_as_connected()
    {
        var (f, _) = await Returned();
        await using var link = f.Link;
        FakeHang? next = null;
        f.Transport.Current.OnDispose = () =>
        {
            next = f.Http.Hang(NewPort);
            _ = f.Link.NetworkChanged();
        };

        await f.Clock.Step(LinkRules.ReturnPatience);
        await LinkFixture.Eventually(() => next?.Asked.IsCompleted == true);

        Assert.Equal(LinkPhase.CheckingLink, f.Link.State.Phase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_old_answer_from_before_the_latest_change_is_asked_again()
    {
        var (f, old) = await Returned();
        await using var link = f.Link;
        var again = f.Http.Hang(OldPort);

        _ = f.Link.NetworkChanged();
        old.Answers();
        await again.Asked.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

        Assert.Equal(LinkPhase.CheckingLink, f.Link.State.Phase);
    }

    // The computer is out of reach, the fifth try's dial stands still, and the number of opens before it went out is given back.
    private static async Task<(LinkFixture Fixture, int Opens)> Reconnecting()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Attempt == 5);
        await f.Clock.Armed();
        var opens = f.Transport.Opens;
        f.Rig.Gate.PauseAt(FakeStep.Open, once: true, skip: opens);
        await f.Clock.Step(TimeSpan.FromSeconds(15));
        await f.Rig.Gate.Reached(FakeStep.Open);
        return (f, opens);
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
}
