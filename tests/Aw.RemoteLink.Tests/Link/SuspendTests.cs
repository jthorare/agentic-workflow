using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>iOS freezes the app when it leaves the screen. A link is never shown as connected again before a probe that began after the return.</summary>
public sealed class SuspendTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Suspend_takes_the_connected_state_away_and_closes_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();

        var state = f.Link.Suspend();

        Assert.Equal(LinkPhase.CheckingLink, state.Phase);
        Assert.Null(state.LocalPort);
        Assert.Equal(LinkPhase.CheckingLink, f.Phases[^1]);
        Assert.Equal(0, f.Transport.SessionsDisposed);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Nothing_is_probed_and_nothing_turns_connected_between_suspend_and_resume()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await f.Clock.Armed();
        _ = f.Link.Suspend();
        var calls = f.Http.Calls.Count;

        await f.Clock.Step(LinkRules.ProbeEvery);
        await Settle();

        Assert.Equal(calls, f.Http.Calls.Count);
        Assert.Equal(LinkPhase.CheckingLink, f.Link.State.Phase);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task After_resume_the_link_reads_connected_only_once_the_probe_has_ended()
    {
        var f = new LinkFixture();
        var first = await f.Connected();
        _ = f.Link.Suspend();
        f.Rig.Gate.PauseAt(FakeStep.HttpCheck);

        var resumed = f.Link.Resume();
        await f.Rig.Gate.Reached(FakeStep.HttpCheck);

        Assert.Equal(LinkPhase.CheckingLink, resumed.Phase);
        Assert.Equal(LinkPhase.CheckingLink, f.Link.State.Phase);
        f.Rig.Gate.Release(FakeStep.HttpCheck);
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(first.LocalPort, f.Link.State.LocalPort);
        Assert.Equal(1, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_that_died_while_the_app_slept_is_never_shown_as_connected()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = f.Link.Suspend();
        f.Http.Up = false;

        _ = f.Link.Resume();
        await f.UntilPhase(LinkPhase.Reconnecting);

        var phases = f.Phases.ToList();
        Assert.Equal([LinkPhase.Connected, LinkPhase.CheckingLink, LinkPhase.Reconnecting], phases.Take(phases.IndexOf(LinkPhase.Reconnecting) + 1).TakeLast(3));
        f.Http.Up = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(2, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    // The answer left the computer before the app slept and is read after it came back: it says nothing about now.
    [Fact, Trait("Lane", "unit")]
    public async Task A_probe_that_began_before_the_app_slept_proves_nothing_after_the_return()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Http.IgnoresCancellation = true;   // the answer is on its way: giving the check up doesn't stop it
        f.Rig.Gate.PauseAt(FakeStep.HttpCheck, skip: 1, once: true);
        await f.Clock.Step(LinkRules.ProbeEvery);
        await f.Rig.Gate.Reached(FakeStep.HttpCheck);
        var again = f.Http.Hang(50001);
        _ = f.Link.Suspend();
        _ = f.Link.Resume();
        await again.Asked;
        var checks = f.Http.CredentialsSeen.Count;

        f.Rig.Gate.Release(FakeStep.HttpCheck);
        await LinkFixture.Eventually(() => f.Http.CredentialsSeen.Count == checks + 1);
        await Task.Delay(50, LinkFixture.Ct);
        Assert.Equal(LinkPhase.CheckingLink, f.Link.State.Phase);

        again.Answers();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_connect_that_finishes_while_the_app_sleeps_waits_for_the_probe_after_the_return()
    {
        var f = new LinkFixture();
        await f.Known();
        f.Rig.Gate.PauseAt(FakeStep.HttpCheck);
        var connecting = f.Link.Connect(LinkFixture.Ct).AsTask();
        await f.Rig.Gate.Reached(FakeStep.HttpCheck);
        _ = f.Link.Suspend();

        f.Rig.Gate.Release(FakeStep.HttpCheck);
        var state = LinkFixture.Unwrap(await connecting);

        Assert.Equal(LinkPhase.CheckingLink, state.Phase);
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(1, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_reconnect_that_finishes_while_the_app_sleeps_waits_for_the_probe_after_the_return()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Rig.Gate.PauseAt(FakeStep.Open);
        var redialing = f.Rig.Gate.Reached(FakeStep.Open);
        f.Transport.Drop();
        await f.Until(() => redialing.IsCompleted);
        _ = f.Link.Suspend();
        f.Rig.Gate.Release(FakeStep.Open);

        await f.Until(() => f.Link.State.Phase == LinkPhase.CheckingLink);

        Assert.Equal(1, f.Phases.Count(static p => p == LinkPhase.Connected));
        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_with_no_suspend_before_it_takes_the_connected_state_away_at_once()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Rig.Gate.PauseAt(FakeStep.HttpCheck);   // why: a check that has ended by the time Resume reads the state reads connected, and rightly

        Assert.Equal(LinkPhase.CheckingLink, f.Link.Resume().Phase);
        f.Rig.Gate.Release(FakeStep.HttpCheck);

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Connect_while_the_link_is_being_checked_opens_nothing_new()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = f.Link.Suspend();

        var state = await f.Connect();

        Assert.Equal(LinkPhase.CheckingLink, state.Phase);
        Assert.Equal(1, f.Transport.Opens);
        _ = await f.Link.Disconnect();
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Disconnect_while_the_app_sleeps_leaves_nothing_open()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = f.Link.Suspend();

        var state = LinkFixture.Unwrap(await f.Link.Disconnect());

        Assert.Equal(LinkPhase.Idle, state.Phase);
        Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
    }

    // Unlock, lock and unlock again faster than the first dial gets a thread: the last unlock still dials.
    [Fact, Trait("Lane", "unit")]
    public async Task Resume_disconnect_resume_in_a_row_still_ends_connected()
    {
        var f = new LinkFixture();
        _ = await f.Connected();

        for (var round = 0; round < 25; round++)
        {
            _ = await f.Link.Disconnect();
            _ = f.Link.Resume();
            _ = await f.Link.Disconnect();
            _ = f.Link.Resume();
            await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        }

        _ = await f.Link.Disconnect();
    }

    private static Task Settle() => Task.Delay(TimeSpan.FromMilliseconds(150), TimeProvider.System, LinkFixture.Ct);
}
