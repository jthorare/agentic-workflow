using Aw.RemoteLink.Core;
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
        await Settle();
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
        Assert.Equal([1, 2, 4], times.Zip(times.Skip(1), static (a, b) => (b - a).TotalSeconds));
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
        f.Rig.Secrets.Refuses = false;

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
        _ = await f.Link.Disconnect();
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
        await Settle();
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

    private static Task Settle() => Task.Delay(TimeSpan.FromMilliseconds(150), TimeProvider.System, LinkFixture.Ct);

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, "it never came");
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, LinkFixture.Ct);
        }
    }
}
