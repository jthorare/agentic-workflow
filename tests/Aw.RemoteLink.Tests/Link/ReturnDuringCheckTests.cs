using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A return or a changed network while a check already waits for its answer: that check is given up and the link is looked at anew.</summary>
public sealed class ReturnDuringCheckTests
{
    private const int OldPort = 50001;
    private const int NewPort = 50002;

    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_waiting_check_is_ended_and_the_dial_starts_1_5_s_after_the_return(bool aNewNetwork)
    {
        var (f, waiting) = await Checking();
        await using var link = f.Link;
        var again = f.Http.Hang(OldPort);

        if (aNewNetwork)
        {
            _ = f.Link.NetworkChanged();
        }
        else
        {
            _ = f.Link.Suspend();
            _ = f.Link.Resume();
        }

        await again.Asked;
        await LinkFixture.Eventually(() => waiting.Cancelled);
        await f.Clock.Step(LinkRules.ReturnPatience - TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, f.Transport.Opens);
        await f.Clock.Step(TimeSpan.FromMilliseconds(1));
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

        Assert.Equal(2, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_quick_look_away_from_a_fine_connection_dials_nothing()
    {
        var (f, waiting) = await Checking();
        await using var link = f.Link;
        var probes = f.Clock.Armings(LinkRules.ProbeEvery);

        _ = f.Link.Suspend();
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(OldPort));
        // The wait for the next probe is the only one left: nothing is armed that could still dial.
        await LinkFixture.Eventually(() => f.Clock.Armings(LinkRules.ProbeEvery) > probes && f.Clock.Waiting.SequenceEqual([LinkRules.ProbeEvery]));
        await f.Clock.Step(LinkRules.ReturnPatience);

        await LinkFixture.Eventually(() => waiting.Cancelled);
        Assert.Equal(1, f.Transport.Opens);
        OneTunnel(f);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_that_ignores_its_cancellation_holds_up_nothing_and_its_late_answer_changes_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Http.IgnoresCancellation = true;
        FakeHang? again = null;
        // why: the keeper is disposed at the end, and a held call that ignores its cancellation would keep it from ending when an assert fails
        try
        {
            f.Rig.Gate.PauseAt(FakeStep.HttpCheckInFlight, skip: 1, once: true);
            await f.Clock.Step(LinkRules.ProbeEvery);
            await f.Rig.Gate.Reached(FakeStep.HttpCheckInFlight);
            again = f.Http.Hang(OldPort);

            _ = f.Link.Suspend();
            _ = f.Link.Resume();
            await again.Asked;
            var watches = f.Clock.Armings(LinkRules.ProbeEvery);
            await f.Clock.Step(LinkRules.ReturnPatience);
            // why: the new port is told before the race sets its own check aside; the next wait for a probe is armed after that
            await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort) && f.Clock.Armings(LinkRules.ProbeEvery) > watches);
            var phases = f.Phases.Count;

            // The late answer says that access ended: it is about a look that was given up.
            f.Http.RevokeAll();
            f.Rig.Gate.Release(FakeStep.HttpCheckInFlight);
            again.Silent();
            await f.Link.ChecksGivenUp.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

            Assert.Equal(LinkState.Connected(NewPort), f.Link.State);
            Assert.Equal(phases, f.Phases.Count);
            OneTunnel(f);
        }
        finally
        {
            f.Rig.Gate.Release(FakeStep.HttpCheckInFlight);
            again?.Silent();
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_given_up_check_that_is_answered_late_sends_no_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Http.IgnoresCancellation = true;
        var waiting = f.Http.Hang(OldPort);
        // why: the keeper is disposed at the end, and a held call that ignores its cancellation would keep it from ending when an assert fails
        try
        {
            await f.Clock.Step(LinkRules.ProbeEvery);
            await waiting.Asked;

            _ = f.Link.Suspend();
            _ = f.Link.Resume();
            await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(OldPort));
            var sent = f.Http.CredentialsSeen.Count;
            waiting.Answers();
            await f.Link.ChecksGivenUp.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

            Assert.Equal(sent, f.Http.CredentialsSeen.Count);
            Assert.Equal(1, f.Transport.Opens);
        }
        finally
        {
            waiting.Answers();
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_of_the_old_tunnel_that_ignores_its_cancellation_does_not_hold_up_the_next_return()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        FakeHang? next = null;
        // why: see above
        try
        {
            _ = f.Link.Suspend();
            f.Http.IgnoresCancellation = true;
            f.Rig.Gate.PauseAt(FakeStep.HttpCheckInFlight, skip: 1, once: true);
            _ = f.Link.Resume();
            await f.Rig.Gate.Reached(FakeStep.HttpCheckInFlight);
            await f.Clock.Step(LinkRules.ReturnPatience);
            await LinkFixture.Eventually(() => f.Link.State == LinkState.Connected(NewPort));

            next = f.Http.Hang(NewPort);
            _ = f.Link.Suspend();
            _ = f.Link.Resume();

            await next.Asked;
        }
        finally
        {
            f.Rig.Gate.Release(FakeStep.HttpCheckInFlight);
            next?.Silent();
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_asked_for_while_one_waits_follows_it()
    {
        var (f, waiting) = await Checking();
        await using var link = f.Link;
        var checks = f.Http.CredentialsSeen.Count;

        f.Link.CheckNow();
        await LinkFixture.Eventually(() => !f.Link.IsCheckAsked);   // taken while the check still waits
        waiting.Answers();

        await LinkFixture.Eventually(() => f.Http.CredentialsSeen.Count == checks + 2);
        Assert.False(waiting.Cancelled);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_return_that_is_left_at_once_while_a_check_waits_dials_nothing()
    {
        var (f, _) = await Checking();
        await using var link = f.Link;
        var again = f.Http.Hang(OldPort);

        _ = f.Link.Suspend();
        _ = f.Link.Resume();
        await again.Asked;
        _ = f.Link.Suspend();
        await f.Clock.Step(LinkRules.ReturnPatience);
        await f.Turned();

        Assert.Equal(1, f.Transport.Opens);
        Assert.Equal(LinkState.CheckingLink, f.Link.State);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_disconnect_does_not_wait_for_a_check_that_ignores_its_cancellation()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        f.Http.IgnoresCancellation = true;
        var waiting = f.Http.Hang(OldPort);
        // why: see above
        try
        {
            await f.Clock.Step(LinkRules.ProbeEvery);
            await waiting.Asked;

            var state = await f.Link.Disconnect().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

            Assert.Equal(LinkState.Idle, LinkFixture.Unwrap(state));
        }
        finally
        {
            waiting.Answers();
        }
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_link_reconnected_after_an_unlock_ends_its_waiting_check_at_a_return()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        f.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Refused, "connection refused"));
        _ = f.Link.Resume();
        await f.UntilPhase(LinkPhase.Reconnecting);
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        var (port, opens) = (f.Link.State.LocalPort!.Value, f.Transport.Opens);
        var waiting = f.Http.Hang(port);
        await f.Clock.Step(LinkRules.ProbeEvery);
        await waiting.Asked;
        var again = f.Http.Hang(port);

        _ = f.Link.Suspend();
        _ = f.Link.Resume();
        await again.Asked;
        await LinkFixture.Eventually(() => waiting.Cancelled);
        await f.Clock.Step(LinkRules.ReturnPatience);
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(opens + 1, f.Transport.Opens);
        Assert.NotEqual(port, f.Link.State.LocalPort);
        OneTunnel(f);
    }

    // Connected, and the check that runs every 15 s waits for its answer.
    private static async Task<(LinkFixture Fixture, FakeHang Waiting)> Checking()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var waiting = f.Http.Hang(OldPort);
        await f.Clock.Step(LinkRules.ProbeEvery);
        await waiting.Asked;
        return (f, waiting);
    }

    private static void OneTunnel(LinkFixture f)
    {
        Assert.Equal(1, f.Transport.SessionsOpened - f.Transport.SessionsDisposed);
        Assert.Equal(1, f.Transport.ForwardsOpened - f.Transport.ForwardsDisposed);
    }
}
