using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class ReconnectTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task A_drop_shows_reconnecting_then_connected_on_a_new_port()
    {
        var f = new LinkFixture();
        var first = await f.Connected();

        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting);
        // why: the step that shows the drop can also reconnect, so the live state may already say Connected
        Assert.False(string.IsNullOrEmpty(f.Rig.Observer.States.First(static s => s.Phase == LinkPhase.Reconnecting).Detail));
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.NotEqual(first.LocalPort, f.Link.State.LocalPort);
        Assert.Equal(2, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reconnect_says_why_its_last_try_failed_and_keeps_that_when_it_gives_up()
    {
        var f = new LinkFixture(reconnectTries: 3);
        _ = await f.Connected();
        f.Machine.Reachable = false;

        f.Transport.Drop();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        var tries = f.Rig.Observer.States.Where(static s => s.Phase == LinkPhase.Reconnecting).Select(static s => s.LastTry).ToList();
        Assert.Equal(new LinkFailure?[] { null, LinkFailure.Unreachable, LinkFailure.Unreachable }, tries);
        Assert.Equal((LinkFailure.ConnectionLost, LinkFailure.Unreachable), (f.Link.State.Failure, f.Link.State.LastTry));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_try_that_is_asked_for_is_made_without_the_pause()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 4);
        // why: the dial waits out the gap after the last one; the pause in front of it is 8 s, so 2 s end neither
        await f.Clock.Step(LinkRules.DialGap);
        var (opens, at) = (f.Transport.Opens, f.Clock.GetUtcNow());
        var told = f.Rig.Observer.States.Count;

        await f.Link.DialNow().WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

        Assert.Equal((opens + 1, at), (f.Transport.Opens, f.Clock.GetUtcNow()));
        // why: a person's ask changes nothing about the computer, so what the last try met still holds
        Assert.All(f.Rig.Observer.States.Skip(told), static s => Assert.Equal(LinkFailure.Unreachable, s.LastTry));
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_try_that_is_asked_for_while_one_runs_starts_no_second_dial()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Rig.Gate.PauseAt(FakeStep.Open);
        var dialling = f.Rig.Gate.Reached(FakeStep.Open);
        f.Transport.Drop();
        await f.Until(() => dialling.IsCompleted);
        await dialling;
        var opens = f.Transport.Opens;

        var first = f.Link.DialNow();
        var second = f.Link.DialNow();
        await Task.Delay(50, LinkFixture.Ct);

        Assert.Equal((opens, false, false), (f.Transport.Opens, first.IsCompleted, second.IsCompleted));
        f.Rig.Gate.Release(FakeStep.Open);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_return_forgets_what_the_tries_before_it_met()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 4);
        await f.Clock.Armed();
        Assert.Equal(LinkFailure.Unreachable, f.Link.State.LastTry);

        _ = f.Link.Suspend();
        _ = f.Link.Resume();

        await LinkFixture.Eventually(() => f.Link.State.LastTry is null);
        Assert.Equal(LinkPhase.Reconnecting, f.Link.State.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reconnect_never_pairs_and_sends_the_stored_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();

        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting);
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(1, f.Machine.PairsMinted);
        Assert.DoesNotContain(LinkPhase.Pairing, f.Phases.Skip(f.Phases.ToList().LastIndexOf(LinkPhase.Connected) - 1));
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_wait_between_reconnect_tries_is_1_2_4_8_then_15_seconds()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;

        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 6);

        var times = f.Rig.Observer.States.Select(static (s, i) => (s, i)).Where(static x => x.s.Phase == LinkPhase.Reconnecting).Select(x => f.Rig.Observer.Times[x.i]).ToList();
        var gaps = times.Zip(times.Skip(1), static (a, b) => (b - a).TotalSeconds).Take(5).ToList();
        Assert.Equal([1, 2, 4, 8, 15], gaps);
        Assert.Equal([1, 2, 3, 4, 5, 6], f.Rig.Observer.States.Where(static s => s.Phase == LinkPhase.Reconnecting).Select(static s => s.Attempt).Take(6).ToList());
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reconnect_that_finds_a_changed_host_key_stops_and_asks_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);

        f.Transport.Drop();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.HostKeyChanged, f.Link.State.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_probe_that_finds_the_access_ended_stops_with_AccessEnded_and_keeps_the_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Http.RevokeAll();

        await f.Clock.Step(LinkRules.ProbeEvery);
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.AccessEnded, f.Link.State.Failure);
        Assert.NotNull((await f.Rig.Secrets.Load(f.Rig.Typed.Id, LinkFixture.Ct)).Credential);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_asked_for_ends_a_revoked_phone_without_waiting_for_the_timer()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Http.RevokeAll();

        f.Link.CheckNow();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.AccessEnded, f.Link.State.Failure);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_check_asked_for_that_finds_nothing_counts_as_one_miss_and_keeps_the_link()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var calls = f.Http.Calls.Count;
        f.Http.Up = false;

        f.Link.CheckNow();
        // why: no step of the clock here. 15 of them fire the probe's timer beside the check that was asked for, and two probes in a row miss
        await LinkFixture.Eventually(() => f.Http.Calls.Count > calls);
        await f.Clock.Armed();   // that probe is over, so it can't read the line below
        Assert.Equal(calls + 1, f.Http.Calls.Count);
        f.Http.Up = true;
        await f.Clock.Step(LinkRules.ProbeEvery);
        await f.Until(() => f.Http.Calls.Count > calls + 1);

        Assert.Equal(LinkPhase.Connected, f.Link.State.Phase);
        Assert.Equal(1, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_probe_that_finds_another_install_stops_with_ComputerChanged_without_sending_the_credential()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var checks = f.Http.CredentialsSeen.Count;
        f.Machine.Served = FakeComputer.OtherInstall;

        await f.Clock.Step(LinkRules.ProbeEvery);
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.ComputerChanged, f.Link.State.Failure);
        Assert.Equal(new InstallChange(FakeComputer.FirstInstall, FakeComputer.OtherInstall), f.Link.State.InstallChange);
        Assert.Equal(checks, f.Http.CredentialsSeen.Count);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sindri_that_restarts_is_waited_for()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.SindriRunning = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State is { Phase: LinkPhase.Reconnecting, Attempt: 3 });

        f.Machine.SindriRunning = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_sindri_that_stays_off_ends_the_reconnect_with_SindriNotRunning()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.SindriRunning = false;
        f.Transport.Drop();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.SindriNotRunning, f.Link.State.Failure);
        Assert.Equal(LinkRules.RestartTries, f.Rig.Observer.Phases.Count(static p => p == LinkPhase.Reconnecting));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Ten_drops_in_a_row_with_a_dispose_that_hangs_still_end_connected_each_time()
    {
        var f = new LinkFixture();
        f.Transport.HangOnDispose = true;
        _ = await f.Connected();

        for (var drop = 1; drop <= 10; drop++)
        {
            f.Transport.Drop();
            await f.UntilPhase(LinkPhase.Reconnecting, drop);
            await f.Until(() => f.Link.State.Phase == LinkPhase.Connected && f.Transport.SessionsOpened == drop + 1);
        }

        Assert.Equal(11, f.Transport.SessionsOpened);
        Assert.Equal(10, f.Transport.SessionsDisposed);
        Assert.Equal(10, f.Transport.ForwardsDisposed);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Disconnect_returns_even_when_every_dispose_hangs()
    {
        var f = new LinkFixture();
        f.Transport.HangOnDispose = true;
        _ = await f.Connected();

        var closing = f.Link.Disconnect().AsTask();
        var first = await Task.WhenAny(closing, Task.Delay(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct));

        Assert.Same(closing, first);
        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_while_connected_probes_at_once_without_waiting_for_the_timer()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var calls = f.Http.Calls.Count;

        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal([LinkPhase.Connected, LinkPhase.CheckingLink, LinkPhase.Connected], f.Phases.TakeLast(3));
        Assert.True(f.Http.Calls.Count >= calls + 2, "who answers, then the credential");
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_after_a_silent_death_reconnects_at_once_when_the_probe_finds_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Http.Up = false;

        _ = f.Link.Resume();
        await f.UntilPhase(LinkPhase.Reconnecting);
        f.Http.Up = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(2, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_while_reconnecting_dials_once_at_once_and_starts_no_second_reconnect()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        // why: no step of the clock here. One too many runs a first try, and the dial after the return then waits out the gap between two dials
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        await f.Clock.Armed();   // the reconnect waits for its first try
        var opens = f.Transport.Opens;
        f.Rig.Gate.PauseAt(FakeStep.Open);

        var state = f.Link.Resume();
        await f.Rig.Gate.Reached(FakeStep.Open);   // the wait ended with no step of the clock

        Assert.Equal((LinkPhase.Reconnecting, opens), (state.Phase, f.Transport.Opens));
        f.Rig.Gate.Release(FakeStep.Open);
        await LinkFixture.Eventually(() => f.Transport.Opens > opens);   // no step: one too many runs a second try
        await f.Clock.Armed();   // that dial failed and the one reconnect waits again
        Assert.Equal((LinkPhase.Reconnecting, opens + 1), (f.Link.State.Phase, f.Transport.Opens));
        _ = await f.Link.Disconnect();
    }

    // The person comes back just as the link is found gone: after the keeper has seen it and before the reconnect has begun.
    [Fact, Trait("Lane", "unit")]
    public async Task A_resume_as_the_drop_is_found_makes_the_first_try_at_once()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var opens = f.Transport.Opens;
        f.Transport.Current.OnDispose = () => _ = f.Link.Resume();
        f.Rig.Gate.PauseAt(FakeStep.Open);

        f.Transport.Drop();

        await f.Rig.Gate.Reached(FakeStep.Open);   // the clock was not stepped, so nothing was waited out
        f.Rig.Gate.Release(FakeStep.Open);
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);   // no step: it would fire a wait
        Assert.Equal(opens + 1, f.Transport.Opens);
        _ = await f.Link.Disconnect();
    }

    // The same while the probe that finds the link gone is still out.
    [Fact, Trait("Lane", "unit")]
    public async Task A_resume_during_the_probe_that_ends_the_link_makes_the_first_try_at_once()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Http.Up = false;
        await f.Clock.Step(LinkRules.ProbeEvery);   // the first miss
        await f.Clock.Armed();   // that probe is over: the gate below holds the second one, not this
        f.Rig.Gate.PauseAt(FakeStep.HttpReached);
        await f.Clock.Step(LinkRules.ProbeEvery);
        await f.Rig.Gate.Reached(FakeStep.HttpReached);   // the second probe is out
        var opens = f.Transport.Opens;
        f.Rig.Gate.PauseAt(FakeStep.Open);

        _ = f.Link.Resume();
        f.Rig.Gate.Release(FakeStep.HttpReached);

        await f.Rig.Gate.Reached(FakeStep.Open);
        Assert.Equal(opens, f.Transport.Opens);
        f.Http.Up = true;
        f.Rig.Gate.Release(FakeStep.Open);
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);   // no step: it would fire a wait
        Assert.Equal(opens + 1, f.Transport.Opens);
        _ = await f.Link.Disconnect();
    }

    // And as Reconnecting is shown, before the wait for the first try has begun.
    [Fact, Trait("Lane", "unit")]
    public async Task A_resume_as_reconnecting_is_shown_makes_the_first_try_at_once()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var opens = f.Transport.Opens;
        f.Rig.Observer.OnChanged = state =>
        {
            if (state.Phase == LinkPhase.Reconnecting)
            {
                f.Rig.Observer.OnChanged = null;
                _ = f.Link.Resume();
            }
        };
        f.Rig.Gate.PauseAt(FakeStep.Open);

        f.Transport.Drop();

        await f.Rig.Gate.Reached(FakeStep.Open);   // the clock was not stepped
        f.Rig.Gate.Release(FakeStep.Open);
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);   // no step: it would fire a wait
        Assert.Equal(opens + 1, f.Transport.Opens);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_when_idle_does_nothing()
    {
        var f = new LinkFixture();

        var state = f.Link.Resume();

        Assert.Equal(LinkPhase.Idle, state.Phase);
        Assert.Equal(0, f.Transport.Opens);
        await Task.CompletedTask;
    }
}
