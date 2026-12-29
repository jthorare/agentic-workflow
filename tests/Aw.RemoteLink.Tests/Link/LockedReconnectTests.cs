using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A locked phone's keychain gives no key. A reconnect that meets it waits for the person to come back; it never gives up and never says an error.</summary>
[Trait("Lane", "unit")]
public sealed class LockedReconnectTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reconnect_waits_while_the_phone_is_locked_and_tries_at_once_after_it(bool secrets)
    {
        var f = await Locked(secrets);

        f.Clock.Advance(TimeSpan.FromHours(8));
        await f.Turned();
        Assert.Equal((LinkPhase.Reconnecting, 1), (f.Link.State.Phase, f.Transport.SessionsOpened));
        Assert.DoesNotContain(f.Rig.Observer.States, static s => s.Failure is not null || s.Detail?.Contains("key", StringComparison.Ordinal) == true);

        Refuse(f, secrets, on: false);
        _ = f.Link.Resume();

        // The clock stands still: the try after the return waits for nothing.
        await Until(() => f.Link.State.Phase == LinkPhase.Connected);
        Assert.Equal(2, f.Transport.SessionsOpened);
        _ = await f.Link.Disconnect();
    }

    [Fact]
    public async Task The_waits_start_over_when_the_try_after_the_return_fails()
    {
        var f = await Locked(secrets: true);
        f.Machine.Reachable = false;
        f.Rig.Secrets.Refuses = false;
        var before = f.Rig.Observer.States.Count;

        _ = f.Link.Resume();
        await f.Until(() => f.Rig.Observer.States.Count >= before + 4);

        var times = f.Rig.Observer.Times.Skip(before).Take(4).ToList();
        // The first wait is 2 s and not 1: a dial begins no sooner than 2 s after the try at the return.
        Assert.Equal([2, 2, 4], times.Zip(times.Skip(1), static (a, b) => (b - a).TotalSeconds));
        _ = await f.Link.Disconnect();
    }

    [Fact]
    public async Task A_disconnect_ends_the_wait()
    {
        var f = await Locked(secrets: true);

        _ = await f.Link.Disconnect();

        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
    }

    [Fact]
    public async Task A_refused_key_with_the_app_on_the_screen_is_one_failed_try()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Rig.Secrets.Refuses = true;

        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 3);
        Assert.Contains("its saved key", f.Link.State.Detail, StringComparison.Ordinal);
        Assert.True(f.Link.State.KeyUnusable);
        f.Rig.Secrets.Refuses = false;

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    // why: the dial that follows can take long, and the phone's key is no longer what stands in its way
    [Fact]
    public async Task A_key_that_reads_again_is_no_longer_blamed_while_the_dial_runs()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Rig.Secrets.Refuses = true;
        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 2);
        Assert.True(f.Link.State.KeyUnusable);
        f.Rig.Gate.PauseAt(FakeStep.Open);
        var dialling = f.Rig.Gate.Reached(FakeStep.Open);
        f.Rig.Secrets.Refuses = false;

        await f.Until(() => dialling.IsCompleted);
        await dialling;

        Assert.Equal((LinkPhase.Reconnecting, false), (f.Link.State.Phase, f.Link.State.KeyUnusable));
        f.Rig.Gate.Release(FakeStep.Open);
        _ = await f.Link.Disconnect();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_key_refused_five_times_with_the_app_open_is_said_and_a_later_return_dials_again(bool secrets)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        Refuse(f, secrets, on: true);
        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting);
        await f.Clock.Step(LinkRules.Backoff(1));   // a loaded box: the clock moves on once more before the test looks
        await f.Clock.Armed();
        var dropped = f.Rig.Observer.Times[f.Rig.Observer.States.ToList().FindIndex(static s => s.Phase == LinkPhase.Reconnecting)];

        await f.UntilPhase(LinkPhase.Failed);

        Assert.Equal(LinkFailure.ConnectionLost, f.Link.State.Failure);
        Assert.Null(f.Link.State.LastTry);   // the phone's own trouble, not a kind of failure to reach the computer
        Assert.True(f.Link.State.KeyUnusable);
        Assert.Contains("its saved key", f.Link.State.Detail, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromSeconds(30), f.Rig.Observer.Times[^1] - dropped);

        Refuse(f, secrets, on: false);
        _ = f.Link.Resume();
        await Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    // why: the limit is for a phone that is open. Were tries behind the lock counted, a locked phone would give up again
    [Fact]
    public async Task A_lock_starts_the_count_of_refused_tries_over()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Rig.Secrets.Refuses = true;
        f.Transport.Drop();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 5);   // four tries were refused with the app open
        _ = f.Link.Suspend();
        await f.Clock.Step(LinkRules.Backoff(5));
        await f.Turned();
        f.Clock.Advance(TimeSpan.FromHours(8));
        await f.Turned();
        Assert.Equal(LinkPhase.Reconnecting, f.Link.State.Phase);

        _ = f.Link.Resume();
        await f.UntilPhase(LinkPhase.Reconnecting, times: 9);   // the try at the return and three more were refused, and it still tries
        Assert.Equal(LinkPhase.Reconnecting, f.Link.State.Phase);
        f.Rig.Secrets.Refuses = false;

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_phone_that_locks_again_right_after_a_return_connects_at_the_next_one(bool secrets)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        Refuse(f, secrets, on: true);
        LockAtTheRead(f, secrets, () => _ = f.Link.Suspend());   // a lock before the dial begins would leave nothing to read
        _ = f.Link.Resume();
        await Until(() => f.Link.State.Phase == LinkPhase.Failed);

        LockAtTheRead(f, secrets, locks: null);
        Refuse(f, secrets, on: false);
        await Until(() => !f.Link.IsDialPending);   // the first return's dial is over
        _ = f.Link.Resume();

        await Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    // why: a dial after a return was made lately, so this one waits out the gap and the lock is sure to come first
    [Fact]
    public async Task A_lock_before_the_dial_begins_leaves_nothing_dialled_until_the_next_return()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect();
        _ = f.Link.Resume();
        await Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
        var opened = f.Transport.SessionsOpened;

        _ = f.Link.Resume();
        _ = f.Link.Suspend();
        await f.Clock.Step(LinkRules.DialGap);
        await Until(() => !f.Link.IsDialPending);
        Assert.Equal((LinkPhase.Idle, opened), (f.Link.State.Phase, f.Transport.SessionsOpened));
        _ = f.Link.Resume();

        await Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
    }

    [Fact]
    public async Task A_phone_revoked_while_it_was_locked_is_told_so_at_the_return_and_tries_no_more()
    {
        var f = await Locked(secrets: true);
        f.Http.RevokeAll();
        f.Rig.Secrets.Refuses = false;

        _ = f.Link.Resume();
        await Until(() => f.Link.State.Phase == LinkPhase.Failed);
        await f.Link.KeeperRun.WaitAsync(TimeSpan.FromSeconds(5), TimeProvider.System, LinkFixture.Ct);
        var opened = f.Transport.SessionsOpened;
        Assert.Equal(0, f.Clock.Waits);
        f.Clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal((LinkFailure.AccessEnded, opened), (f.Link.State.Failure, f.Transport.SessionsOpened));
    }

    // The link dropped, the app left the screen, and the try that came then got no key.
    private static async Task<LinkFixture> Locked(bool secrets)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        f.Transport.Drop();
        await Until(() => f.Link.State.Phase == LinkPhase.Reconnecting);
        _ = f.Link.Suspend();
        Refuse(f, secrets, on: true);
        await f.Clock.Step(LinkRules.Backoff(1));
        await f.Turned();   // the try met the lock, and the keeper waits for the return
        return f;
    }

    private static void Refuse(LinkFixture f, bool secrets, bool on)
    {
        if (secrets)
        {
            f.Rig.Secrets.Refuses = on;
        }
        else
        {
            f.Rig.Keys.Refuses = on;
        }
    }

    private static void LockAtTheRead(LinkFixture f, bool secrets, Action? locks)
    {
        if (secrets)
        {
            f.Rig.Secrets.Reading = locks;
        }
        else
        {
            f.Rig.Keys.Reading = locks;
        }
    }

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "it never came");
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, LinkFixture.Ct);
        }
    }
}
