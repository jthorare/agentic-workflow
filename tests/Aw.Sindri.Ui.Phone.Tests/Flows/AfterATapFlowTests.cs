using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What the lock and the unlock dial after the person tapped: a failed "Try again", a disconnect, another computer (issue 6310).</summary>
[Trait("Lane", "unit")]
public sealed class AfterATapFlowTests
{
    // why: these tests want a link that gave up, which the app's own link does only when the phone can't use its key
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true)) { KeepTrying = false };

    [Fact]
    public void A_refused_Retry_is_dialled_again_at_the_unlock() => _rig.Run(async () =>
    {
        var home = await LostForGood();
        _rig.Machine.Reachable = true;
        _rig.Transport.FailNextOpen(Refused);
        await Soon(home.Retry.Run(), "Try again");
        Assert.Equal(LinkFailure.ConnectionRefused, _rig.App.Session.StateOf(PhoneRig.Studio.Id).Failure);

        await LeaveUntilLocked();
        await Unlock();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void A_disconnect_after_a_refused_Retry_leaves_nothing_to_dial() => _rig.Run(async () =>
    {
        var home = await LostForGood();
        _rig.Machine.Reachable = true;
        _rig.Transport.FailNextOpen(Refused);
        await Soon(home.Retry.Run(), "Try again");
        await Soon(_rig.App.Session.Stop(), "the disconnect");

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
        await Soon(_rig.Tap(), "the tap");
        _ = await _rig.Until<FailureViewModel>();
        await Soon(_rig.App.Leave(), "leaving the app");
        await Soon(_rig.App.Return(), "the return");
        await _rig.Until(() => !_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending && _rig.LinkPhaseOf(0) == LinkPhase.Failed, clock: true);
        _rig.Machine.Reachable = true;
        Arrange(cause);
        await Soon(_rig.App.Session.Connect(), "the connect");
        Assert.NotEqual(LinkPhase.Connected, _rig.LinkPhaseOf(0));

        await NothingIsDialledAtTheUnlock();
    });

    [Fact]
    public void A_lost_computer_is_not_dialled_after_the_person_picked_another() => _rig.Run(async () =>
    {
        var home = await LostForGood();
        await Soon(home.OpenComputers.Run(), "the computers list");
        _rig.Machine.Reachable = true;

        // This phone doesn't know the second one's host key, so it stops at the question.
        await Soon(_rig.Tap(1), "the tap on the second computer");
        _ = await _rig.Until<FingerprintViewModel>();

        await NothingIsDialledAtTheUnlock();
    });

    [Theory]
    [InlineData(true)]   // the first one's dial is under way
    [InlineData(false)]   // it waits out the 2 s after the last dial
    public void A_first_computer_that_is_not_up_again_yet_is_let_go_when_another_is_picked(bool dialling)
    {
        _rig.Store.Data = _rig.Store.Data with { LockAfter = TimeSpan.Zero };   // every return locks, with the clock standing still
        _rig.Run(async () =>
        {
            await _rig.Paired(PhoneRig.Studio);
            await _rig.Known(PhoneRig.Work);
            await Soon(_rig.Tap(), "the tap");
            _ = await _rig.Until<HomeViewModel>();
            if (!dialling)
            {
                // why: the dial of this unlock holds the next one back for 2 s, and the clock stands still
                _rig.Transport.FailNextOpen(Refused);
                await LockAtOnce();
                await Unlock();
                await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Reconnecting);
            }

            await LockAtOnce();
            if (dialling)
            {
                _rig.Gate.PauseAt(FakeStep.Open, skip: _rig.Transport.Opens, once: true);
            }

            await Unlock();
            if (dialling)
            {
                await Soon(_rig.Gate.Reached(FakeStep.Open), "the dial at the unlock");
            }

            await PickTheSecondAndLetTheFirstDial();
        });
    }

    [Fact]
    public void A_first_computer_that_was_never_up_is_let_go_when_another_is_picked() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        _rig.Machine.Reachable = false;
        await Soon(_rig.Tap(), "the tap");
        _ = await _rig.Until<FailureViewModel>();
        _rig.Machine.Reachable = true;
        _rig.Gate.PauseAt(FakeStep.Open, skip: _rig.Transport.Opens, once: true);
        await LeaveUntilLocked();
        await Unlock();
        await Soon(_rig.Gate.Reached(FakeStep.Open), "the dial at the unlock");

        await PickTheSecondAndLetTheFirstDial();
    });

    // why: a change of the link that was told from its own thread can reach the UI thread after the lock began to close the links
    [Fact]
    public void A_late_word_from_the_link_after_the_lock_keeps_the_computer_to_dial() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await Soon(_rig.Tap(), "the tap");
        _ = await _rig.Until<HomeViewModel>();
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var cancel = TestContext.Current.CancellationToken;
        HoldTheNextRead(reading, release);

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
        var arrived = WatchForAWord();
        await Task.Yield();   // the late word arrives now, while the link still reads reconnecting
        Assert.True(arrived(), "the late word from the link didn't arrive after the close began");
        _rig.Secrets.Reading = null;
        release.Set();
        await Soon(closed, "the close of the links at the lock");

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
        await Soon(_rig.Tap(), "the tap");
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
        await Unlock();

        // why: the link decides in the call whether a dial follows, so there is nothing to wait for
        Assert.Equal((false, opens), (_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending, _rig.Transport.Opens));
    }

    // Holds the link's own read while it tries again, and never the UI thread's.
    private void HoldTheNextRead(ManualResetEventSlim reading, ManualResetEventSlim release)
    {
        var cancel = TestContext.Current.CancellationToken;
        _rig.Secrets.Reading = () =>
        {
            if (SynchronizationContext.Current is not null || _rig.LinkPhaseOf(0) != LinkPhase.Reconnecting)
            {
                return;
            }

            reading.Set();
            _ = release.Wait(TimeSpan.FromSeconds(10), cancel);
        };
    }

    // Tells afterwards whether the session passed a word of the link on since this call.
    private Func<bool> WatchForAWord()
    {
        var (told, arrived) = (_rig.App.Session.Listener, false);
        _rig.App.Session.Listener = id =>
        {
            arrived = true;
            told?.Invoke(id);
        };
        return () => arrived;
    }

    // From the first computer's tabs or from the list, with its dial not through yet.
    private async Task PickTheSecondAndLetTheFirstDial()
    {
        if (_rig.App.Screen is HomeViewModel home)
        {
            await Soon(home.OpenComputers.Run(), "the computers list");
        }

        await Soon(_rig.Tap(1), "the tap on the second computer");
        await _rig.Until(() => _rig.LinkPhaseOf(1) == LinkPhase.Connected);
        _rig.Gate.Release(FakeStep.Open);
        for (var i = 0; i < 10; i++)
        {
            _rig.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(20), TimeProvider.System, TestContext.Current.CancellationToken);
        }

        Assert.Equal((LinkPhase.Idle, LinkPhase.Connected), (_rig.LinkPhaseOf(0), _rig.LinkPhaseOf(1)));
    }

    private async Task LockAtOnce()
    {
        await Soon(_rig.App.Leave(), "leaving the app");
        await Soon(_rig.App.Return(), "the return to the lock");
        _ = _rig.On<LockViewModel>();
    }

    private static async Task Soon(Task step, string what)
    {
        var first = await Task.WhenAny(step, Task.Delay(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken));
        Assert.True(first == step, $"{what} didn't end within 10 s");
        await step;
    }

    private Task Unlock() => Soon(_rig.On<LockViewModel>().Unlock.Run(), "the unlock");

    private async Task LeaveUntilLocked()
    {
        await Soon(_rig.App.Leave(), "leaving the app");
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await Soon(_rig.App.Return(), "the return to the lock");
        _ = _rig.On<LockViewModel>();
    }
}
