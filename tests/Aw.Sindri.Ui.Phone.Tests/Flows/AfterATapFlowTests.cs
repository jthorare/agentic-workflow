using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What the lock and the unlock dial after the person tapped: a failed "Retry", a disconnect, another computer (issue 6310).</summary>
[Trait("Lane", "unit")]
public sealed class AfterATapFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));

    [Fact]
    public void A_refused_Retry_is_dialled_again_at_the_unlock() => _rig.Run(async () =>
    {
        var home = await LostForGood();
        _rig.Machine.Reachable = true;
        _rig.Transport.FailNextOpen(Refused);
        await home.Retry.Run();
        Assert.Equal(LinkFailure.ConnectionRefused, _rig.App.Session.StateOf(PhoneRig.Studio.Id).Failure);

        await LeaveUntilLocked();
        await _rig.On<LockViewModel>().Unlock.Run();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void A_disconnect_after_a_refused_Retry_leaves_nothing_to_dial() => _rig.Run(async () =>
    {
        var home = await LostForGood();
        _rig.Machine.Reachable = true;
        _rig.Transport.FailNextOpen(Refused);
        await home.Retry.Run();
        await _rig.App.Session.Stop();

        await NothingIsDialledAtTheUnlock();
    });

    [Theory]
    [InlineData(LinkFailure.KeyRejected)]
    [InlineData(LinkFailure.HostKeyChanged)]
    [InlineData(LinkFailure.AccessEnded)]
    public void A_computer_that_was_to_be_dialled_and_now_needs_the_person_is_left_alone(LinkFailure cause) => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();
        await _rig.App.Leave();
        await _rig.App.Return();
        await _rig.Until(() => !_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending && _rig.LinkPhaseOf(0) == LinkPhase.Failed, clock: true);
        _rig.Machine.Reachable = true;
        Arrange(cause);
        await _rig.App.Session.Connect();
        Assert.NotEqual(LinkPhase.Connected, _rig.LinkPhaseOf(0));

        await NothingIsDialledAtTheUnlock();
    });

    [Fact]
    public void A_lost_computer_is_not_dialled_after_the_person_picked_another() => _rig.Run(async () =>
    {
        var home = await LostForGood();
        await home.OpenComputers.Run();
        _rig.Machine.Reachable = true;

        // The computer behind the fakes doesn't have this one's key, so it ends at once.
        await _rig.Tap(1);
        _ = await _rig.Until<FailureViewModel>();

        await NothingIsDialledAtTheUnlock();
    });

    // why: a change of the link that was told from its own thread can reach the UI thread after the lock began to close the links
    [Fact]
    public void A_late_word_from_the_link_after_the_lock_keeps_the_computer_to_dial() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var cancel = TestContext.Current.CancellationToken;
        _rig.Secrets.Reading = () =>
        {
            if (_rig.LinkPhaseOf(0) != LinkPhase.Reconnecting)
            {
                return;
            }

            reading.Set();
            release.Wait(cancel);
        };

        // why: nothing is awaited from here to the lock's close, so what the link says meanwhile waits in the UI thread's line
        _rig.Transport.Drop();
        for (var i = 0; !reading.IsSet; i++)
        {
            Assert.True(i < 4000, "the link never tried again");
            _rig.Clock.Advance(TimeSpan.FromSeconds(1));
            _ = reading.Wait(TimeSpan.FromMilliseconds(1), cancel);
        }

        _rig.App.Session.Suspend();
        var closed = _rig.App.Session.StopAll();
        await Task.Yield();   // the late word arrives now, while the link still reads reconnecting
        _rig.Secrets.Reading = null;
        release.Set();
        await closed;

        _rig.App.Session.Resume();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void The_banner_stops_saying_no_network_when_it_is_back() => _rig.Run(async () =>
    {
        var home = await LostForGood(refused: true);
        _rig.System.HasNetwork = false;
        Assert.Equal("No network on this phone", home.Banner);
        var told = false;
        home.PropertyChanged += (_, e) => told |= string.Equals(e.PropertyName, nameof(HomeViewModel.Banner), StringComparison.Ordinal);

        _rig.System.HasNetwork = true;
        _rig.System.ChangeNetwork();

        Assert.True(told);
        Assert.Equal("Lost the connection: refused the connection", home.Banner);
    });

    private static SshOpenFailure Refused => new(SshOpenFailureKind.Refused, "connection refused");

    // Connected, then gone, until the tries ran out: nothing answered, or every try was refused.
    private async Task<HomeViewModel> LostForGood(bool refused = false)
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        _rig.Machine.Reachable = refused;
        for (var i = 0; refused && i < LinkRules.ReconnectTries; i++)
        {
            _rig.Transport.FailNextOpen(Refused);   // one for each try
        }

        _rig.Transport.Drop();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Failed && home.CanRetry, clock: true);
        return home;
    }

    private void Arrange(LinkFailure cause)
    {
        if (cause == LinkFailure.KeyRejected)
        {
            _rig.Machine.AuthorizedKeys = string.Empty;
        }
        else if (cause == LinkFailure.HostKeyChanged)
        {
            _rig.Machine.HostKey = new HostKeyOffer("ssh-ed25519", "SHA256other", 256);
        }
        else
        {
            _rig.Http.RevokeAll();
        }
    }

    private async Task NothingIsDialledAtTheUnlock()
    {
        await LeaveUntilLocked();
        var opens = _rig.Transport.Opens;
        await _rig.On<LockViewModel>().Unlock.Run();

        // why: the link decides in the call whether a dial follows, so there is nothing to wait for
        Assert.Equal((false, opens), (_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending, _rig.Transport.Opens));
    }

    private async Task LeaveUntilLocked()
    {
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        _ = _rig.On<LockViewModel>();
    }
}
