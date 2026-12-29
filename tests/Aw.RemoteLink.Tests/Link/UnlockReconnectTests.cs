using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>The computer isn't there at the unlock: a link that was up goes on as after a drop (issue 6310).</summary>
[Trait("Lane", "unit")]
public sealed class UnlockReconnectTests
{
    [Fact]
    public async Task A_computer_that_refuses_and_refuses_and_then_is_up_is_connected_without_a_tap()
    {
        var f = await Unlocked(Refused(1));
        await using var link = f.Link;
        Assert.Equal((1, LinkFailure.ConnectionRefused), (f.Link.State.Attempt, f.Link.State.LastTry));
        f.Transport.FailNextOpen(Failure);

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal((1, 0), (f.Machine.PairsMinted, f.Transport.PasswordUses));
        Assert.DoesNotContain(LinkPhase.Failed, f.Phases);
    }

    [Fact]
    public async Task The_waits_after_the_unlock_grow()
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        var from = f.Rig.Observer.States.Count - 1;
        // why: the dial at the unlock leaves its 2 s gap wait on the clock. Until takes that for the wait before the first try, and steps past a
        // keeper that has none yet. So both waits are there before the first second goes by, and again before the one that ends the gap.
        await LinkFixture.Eventually(() => f.Clock.Waits == 2);
        await f.Clock.Step(TimeSpan.FromSeconds(1));
        await LinkFixture.Eventually(() => f.Clock.Waits == 2);

        await f.Until(() => f.Link.State.Attempt == 6);

        var times = f.Rig.Observer.States.Select(static (s, i) => (s, i)).Skip(from).Where(static x => x.s.Phase == LinkPhase.Reconnecting).Select(x => f.Rig.Observer.Times[x.i]).ToList();
        // The first wait is 2 s and not 1: a dial begins no sooner than 2 s after the one at the unlock.
        Assert.Equal([2, 2, 4, 8, 15], times.Zip(times.Skip(1), static (a, b) => (b - a).TotalSeconds));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lock_ends_the_tries_and_the_next_unlock_starts_anew(bool duringADial)
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        if (duringADial)
        {
            f.Rig.Gate.PauseAt(FakeStep.Open, skip: f.Transport.Opens, once: true);
            var dialling = f.Rig.Gate.Reached(FakeStep.Open);
            await f.Until(() => dialling.IsCompleted);
        }
        else
        {
            await f.Until(() => f.Link.State.Attempt == 4);
        }

        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        var opens = f.Transport.Opens;
        f.Clock.Advance(TimeSpan.FromHours(1));
        _ = f.Link.NetworkChanged();
        await f.AtRest();
        Assert.Equal((LinkPhase.Idle, opens), (f.Link.State.Phase, f.Transport.Opens));

        _ = f.Link.Resume();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        Assert.Equal(1, f.Link.State.Attempt);
        f.Machine.Reachable = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    // why: the app can leave without a lock, and iOS lets it run for a moment
    [Fact]
    public async Task Nothing_dials_off_the_screen_and_the_return_dials_at_once()
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        await LinkFixture.Eventually(() => f.Clock.Waits == 2);   // the dial's gap and the wait before the first try
        var opens = f.Transport.Opens;

        _ = f.Link.Suspend();
        var tried = f.NextTry();
        f.Clock.Advance(TimeSpan.FromMinutes(2));
        await tried;
        Assert.Equal(opens, f.Transport.Opens);
        Assert.Empty(f.Clock.Waiting);
        f.Machine.Reachable = true;
        _ = f.Link.Resume();

        // The clock stands still: the try after the return waits for nothing.
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(opens + 1, f.Transport.Opens);
    }

    [Theory]
    [InlineData(LinkFailure.KeyRejected)]
    [InlineData(LinkFailure.HostKeyChanged)]
    public async Task A_cause_that_needs_the_person_ends_the_tries(LinkFailure reason)
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        f.Machine.Reachable = true;
        if (reason == LinkFailure.KeyRejected)
        {
            f.Machine.AuthorizedKeys = string.Empty;
        }
        else
        {
            f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);
        }

        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);
        var opens = f.Transport.Opens;
        f.Clock.Advance(TimeSpan.FromHours(1));
        await f.AtRest();

        Assert.Equal((reason, opens), (f.Link.State.Failure, f.Transport.Opens));
        Assert.DoesNotContain(LinkPhase.CheckingHostKey, f.Phases);
    }

    [Fact]
    public async Task A_disconnect_ends_the_tries()
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;

        _ = await f.Link.Disconnect();
        var opens = f.Transport.Opens;
        f.Clock.Advance(TimeSpan.FromHours(1));
        await f.AtRest();

        Assert.Equal((LinkPhase.Idle, opens), (f.Link.State.Phase, f.Transport.Opens));
    }

    [Fact]
    public async Task A_tap_during_a_wait_dials_at_once_and_only_once()
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        await f.Until(() => f.Link.State.Attempt == 4);
        // why: the dial waits out the gap after the last one; the wait in front of it is 8 s, so 2 s end neither
        await f.Clock.Step(LinkRules.DialGap);
        f.Machine.Reachable = true;
        var (opens, at) = (f.Transport.Opens, f.Clock.GetUtcNow());

        var first = f.Link.DialNow();
        var second = f.Link.DialNow();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

        Assert.Equal((LinkPhase.Connected, opens + 1, at), (f.Link.State.Phase, f.Transport.Opens, f.Clock.GetUtcNow()));
    }

    [Fact]
    public async Task A_changed_network_ends_the_wait()
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        await f.Until(() => f.Link.State.Attempt == 4);
        await f.Clock.Step(LinkRules.DialGap);
        f.Machine.Reachable = true;
        var at = f.Clock.GetUtcNow();

        _ = f.Link.NetworkChanged();

        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(at, f.Clock.GetUtcNow());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task After_the_tries_run_out_a_return_or_a_changed_network_starts_them_again(bool changedNetwork)
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false, reconnectTries: 3);
        await using var link = f.Link;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);
        Assert.Equal((LinkFailure.ConnectionLost, LinkFailure.Unreachable), (f.Link.State.Failure, f.Link.State.LastTry));

        // Given up: no timer dials from here.
        var opens = f.Transport.Opens;
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        await f.AtRest();
        Assert.Equal((LinkPhase.Failed, opens), (f.Link.State.Phase, f.Transport.Opens));

        if (changedNetwork)
        {
            _ = f.Link.NetworkChanged();
        }
        else
        {
            _ = f.Link.Suspend();
            _ = f.Link.Resume();
        }

        await f.Until(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        f.Machine.Reachable = true;
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_key_the_phone_cannot_read_on_the_screen_is_one_try_of_five(bool readsAgain)
    {
        var f = await Unlocked(static f => f.Rig.Secrets.Refuses = true);
        await using var link = f.Link;
        Assert.True(f.Link.State.KeyUnusable);
        f.Rig.Secrets.Refuses = !readsAgain;

        await f.Until(() => f.Link.State.Phase is LinkPhase.Connected or LinkPhase.Failed);

        Assert.Equal(readsAgain ? LinkPhase.Connected : LinkPhase.Failed, f.Link.State.Phase);
        Assert.Equal(!readsAgain, f.Link.State.KeyUnusable);
    }

    // why: only a link that was up goes on by timer; one that never was is dialled once for each return or changed network
    [Fact]
    public async Task A_link_that_was_never_up_is_dialled_once_and_then_left_alone()
    {
        var f = new LinkFixture();
        await f.Known();
        // Paired in an earlier run of the app: this link was never up.
        await using (var earlier = new ComputerLink(f.Rig.Typed, f.Rig.Ports, new LinkEnvironment(f.Rig.Observer, f.Clock, "joi-phone")))
        {
            Assert.Equal(LinkPhase.Connected, LinkFixture.Unwrap(await earlier.Connect(LinkFixture.Ct)).Phase);
        }

        await using var link = f.Link;
        var (opens, phases) = (f.Transport.Opens, f.Phases.Count);
        f.Machine.Reachable = false;
        Assert.Equal(LinkFailure.Unreachable, (await f.Connect()).Failure);

        _ = f.Link.NetworkChanged();
        await LinkFixture.Eventually(() => f.Transport.Opens == opens + 2 && f.Link.State.Failure == LinkFailure.Unreachable);
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        await f.AtRest();

        Assert.Equal(opens + 2, f.Transport.Opens);
        Assert.DoesNotContain(LinkPhase.Reconnecting, f.Phases.Skip(phases));
    }

    // why: a plain connect asks for the same link as before, so what was up before it still counts
    [Fact]
    public async Task A_lock_before_a_new_connect_ended_goes_on_trying_after_the_unlock()
    {
        var f = await LockedDuring(static link => link.Connect(LinkFixture.Ct));
        await using var link = f.Link;

        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        f.Machine.Reachable = true;

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    // why: these put something new on the computer, so what was up before them counts no more
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_lock_before_a_pair_or_an_install_ended_leaves_one_dial_at_the_unlock(bool install)
    {
        var f = await LockedDuring(link => install ? link.InstallKey(new LinkPassword("correct-horse-battery"), LinkFixture.Ct) : link.PairAgain(LinkFixture.Ct));
        await using var link = f.Link;
        var opens = f.Transport.Opens;

        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Failure == LinkFailure.Unreachable);
        f.Clock.Advance(TimeSpan.FromMinutes(10));
        await f.AtRest();

        Assert.Equal((LinkPhase.Failed, opens + 1), (f.Link.State.Phase, f.Transport.Opens));
    }

    [Fact]
    public async Task An_app_that_leaves_while_the_unlock_reads_the_key_dials_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        var opens = f.Transport.Opens;
        f.Rig.Keys.Reading = () => _ = f.Link.Suspend();

        _ = f.Link.Resume();
        await f.Until(() => !f.Link.IsDialPending);

        Assert.Equal((LinkPhase.Idle, opens), (f.Link.State.Phase, f.Transport.Opens));
    }

    // why: "try now" and then leaving at once must not dial off the screen (a follow-up of 6402)
    [Fact]
    public async Task An_app_that_leaves_right_after_a_tap_dials_nothing()
    {
        var f = await Unlocked(static f => f.Machine.Reachable = false);
        await using var link = f.Link;
        await f.Until(() => f.Link.State.Attempt == 4);
        await f.Clock.Step(LinkRules.DialGap);
        var opens = f.Transport.Opens;
        f.Rig.Keys.Reading = () => _ = f.Link.Suspend();

        await f.Link.DialNow().WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);

        Assert.Equal((LinkPhase.Reconnecting, opens), (f.Link.State.Phase, f.Transport.Opens));
        f.Rig.Keys.Reading = null;
        f.Machine.Reachable = true;
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    private static SshOpenFailure Failure => new(SshOpenFailureKind.Refused, "connection refused");

    private static Action<LinkFixture> Refused(int times) => f =>
    {
        for (var i = 0; i < times; i++)
        {
            f.Transport.FailNextOpen(Failure);
        }
    };

    // Connected, locked (the app left and disconnected), then unlocked with the computer as `away` leaves it.
    private static async Task<LinkFixture> Unlocked(Action<LinkFixture> away, int reconnectTries = LinkRules.ReconnectTries)
    {
        var f = new LinkFixture(reconnectTries: reconnectTries);
        _ = await f.Connected();
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        away(f);
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        return f;
    }

    // Connected, disconnected, and then the app locks while a new call is at its first open. The computer is gone from here on.
    private static async Task<LinkFixture> LockedDuring(Func<ComputerLink, ValueTask<Result<LinkState>>> call)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        f.Rig.Gate.PauseAt(FakeStep.Open, skip: f.Transport.Opens, once: true);
        var calling = call(f.Link);
        await f.Rig.Gate.Reached(FakeStep.Open).WaitAsync(LinkFixture.Ct);
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        _ = await calling;
        f.Machine.Reachable = false;
        return f;
    }
}
