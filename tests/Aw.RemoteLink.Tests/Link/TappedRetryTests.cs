using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A person's "Retry" that fails doesn't turn the tries off, and what needs the person is still never dialled by itself (issue 6310).</summary>
[Trait("Lane", "unit")]
public sealed class TappedRetryTests
{
    [Fact]
    public async Task A_refused_tap_after_the_tries_ran_out_goes_on_trying_after_the_unlock()
    {
        var f = new LinkFixture(reconnectTries: 3);
        _ = await f.Connected();
        await using var link = f.Link;
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);
        f.Machine.Reachable = true;
        f.Transport.FailNextOpen(Refused);
        Assert.Equal(LinkFailure.ConnectionRefused, (await f.Connect()).Failure);

        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        f.Transport.FailNextOpen(Refused);
        _ = f.Link.Resume();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    // why: paired in an earlier run of the app, so this link was never up
    [Fact]
    public async Task A_return_dials_a_link_that_was_refused()
    {
        var f = new LinkFixture();
        await f.Known();
        await using (var earlier = new ComputerLink(f.Rig.Typed, f.Rig.Ports, new LinkEnvironment(f.Rig.Observer, f.Clock, "joi-phone")))
        {
            Assert.Equal(LinkPhase.Connected, LinkFixture.Unwrap(await earlier.Connect(LinkFixture.Ct)).Phase);
        }

        await using var link = f.Link;
        f.Transport.FailNextOpen(Refused);
        Assert.Equal(LinkFailure.ConnectionRefused, (await f.Connect()).Failure);

        _ = f.Link.Suspend();
        _ = f.Link.Resume();

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Fact]
    public async Task A_tap_right_after_an_unlock_does_not_stop_the_tries()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        f.Transport.FailNextOpen(Refused);
        _ = f.Link.Resume();
        await LinkFixture.Eventually(() => f.Link.State.Phase == LinkPhase.Reconnecting);

        // why: the dial of the next unlock waits out the 2 s after the one above, and the tap comes before it
        _ = f.Link.Suspend();
        _ = await f.Link.Disconnect();
        f.Transport.FailNextOpen(Refused);
        f.Transport.FailNextOpen(Refused);
        _ = f.Link.Resume();
        Assert.Equal(LinkFailure.ConnectionRefused, (await f.Connect()).Failure);

        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);
    }

    [Theory]
    [InlineData(LinkFailure.KeyRejected)]
    [InlineData(LinkFailure.HostKeyChanged)]
    [InlineData(LinkFailure.AccessEnded)]
    [InlineData(null)]   // the computer's host key isn't pinned: the question waits
    public async Task What_needs_the_person_after_a_tap_is_never_dialled_by_itself(LinkFailure? cause)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        await using var link = f.Link;
        _ = await f.Link.Disconnect();
        await Arrange(f, cause);
        var tapped = await f.Connect();
        Assert.True(tapped.Failure == cause || tapped.Phase == LinkPhase.CheckingHostKey, tapped.ToString());
        var opens = f.Transport.Opens;

        _ = f.Link.NetworkChanged();
        _ = f.Link.Suspend();
        _ = f.Link.Resume();
        f.Clock.Advance(TimeSpan.FromHours(1));
        await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, LinkFixture.Ct);

        Assert.Equal((opens, false), (f.Transport.Opens, f.Link.IsDialPending));
    }

    private static SshOpenFailure Refused => new(SshOpenFailureKind.Refused, "connection refused");

    private static async Task Arrange(LinkFixture f, LinkFailure? cause)
    {
        if (cause == LinkFailure.KeyRejected)
        {
            f.Machine.AuthorizedKeys = string.Empty;
        }
        else if (cause == LinkFailure.HostKeyChanged)
        {
            f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);
        }
        else if (cause == LinkFailure.AccessEnded)
        {
            f.Http.RevokeAll();
        }
        else
        {
            await f.Rig.Secrets.Save(f.Link.Computer.Id, StoredLink.Empty, LinkFixture.Ct);
        }
    }
}
