using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

public sealed class ResumeTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task Resume_from_idle_dials_with_the_stored_credential_and_never_pairs_or_sends_a_password()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect(LinkFixture.Ct);
        var phases = f.Phases.Count;

        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(1, f.Machine.PairsMinted);
        Assert.Equal(0, f.Transport.PasswordUses);
        Assert.DoesNotContain(LinkPhase.Pairing, f.Phases.Skip(phases));
        await f.Link.Disconnect(LinkFixture.Ct);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_from_idle_with_no_stored_credential_stays_idle_and_opens_nothing()
    {
        var f = new LinkFixture();
        await f.Known();

        var state = f.Link.Resume();
        await Settle();

        Assert.Equal(LinkPhase.Idle, state.Phase);
        Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
        Assert.Equal(0, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_after_the_tries_ran_out_dials_again_without_pairing()
    {
        var f = new LinkFixture(reconnectTries: 3);
        _ = await f.Connected();
        f.Machine.Reachable = false;
        f.Transport.Drop();
        await f.Until(() => f.Link.State.Failure == LinkFailure.ConnectionLost);
        f.Machine.Reachable = true;

        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Connected);

        Assert.Equal(1, f.Machine.PairsMinted);
        await f.Link.Disconnect(LinkFixture.Ct);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Resume_from_idle_with_a_host_key_that_changed_ends_in_HostKeyChanged_and_asks_nothing()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect(LinkFixture.Ct);
        f.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);

        _ = f.Link.Resume();
        await f.Until(() => f.Link.State.Phase == LinkPhase.Failed);

        Assert.Equal(LinkFailure.HostKeyChanged, f.Link.State.Failure);
        Assert.DoesNotContain(LinkPhase.CheckingHostKey, f.Phases);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LinkFailure.RemoteOff)]
    [InlineData(LinkFailure.AccessEnded)]
    [InlineData(LinkFailure.ComputerChanged)]
    public async Task Resume_from_another_failure_does_nothing(LinkFailure reason)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect(LinkFixture.Ct);
        switch (reason)
        {
            case LinkFailure.RemoteOff:
                f.Machine.RemoteEnabled = false;
                break;
            case LinkFailure.AccessEnded:
                f.Http.RevokeAll();
                break;
            default:
                f.Machine.Install = FakeComputer.OtherInstall;
                break;
        }

        Assert.Equal(reason, (await f.Connect()).Failure);
        var opens = f.Transport.Opens;

        var state = f.Link.Resume();
        await Settle();

        Assert.Equal(reason, state.Failure);
        Assert.Equal(opens, f.Transport.Opens);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_changed_computer_names_the_old_and_the_new_install_in_the_detail()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect(LinkFixture.Ct);
        f.Machine.Install = FakeComputer.OtherInstall;

        var state = await f.Connect();

        Assert.Contains(FakeComputer.FirstInstall.Value, state.Detail, StringComparison.Ordinal);
        Assert.Contains(FakeComputer.OtherInstall.Value, state.Detail, StringComparison.Ordinal);
    }

    // The app unlocks and locks again at once. Whether the dial has begun or still waits for a thread, the lock wins.
    [Fact, Trait("Lane", "unit")]
    public async Task Disconnect_right_after_resume_leaves_no_dial_behind()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        _ = await f.Link.Disconnect(LinkFixture.Ct);

        for (var round = 0; round < 25; round++)
        {
            _ = f.Link.Resume();
            _ = await f.Link.Disconnect(LinkFixture.Ct);
            await Task.Delay(TimeSpan.FromMilliseconds(10), LinkFixture.Ct);

            Assert.Equal(LinkPhase.Idle, f.Link.State.Phase);
            Assert.Equal(f.Transport.SessionsOpened, f.Transport.SessionsDisposed);
        }
    }

    // Resume dials in the background; a short real wait lets a wrong dial show itself before the test looks.
    private static Task Settle() => Task.Delay(TimeSpan.FromMilliseconds(150), LinkFixture.Ct);
}
