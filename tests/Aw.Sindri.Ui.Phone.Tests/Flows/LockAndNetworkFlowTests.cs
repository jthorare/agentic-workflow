using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The lock, a second computer and a second change of network, met while a dial runs.</summary>
[Trait("Lane", "unit")]
public sealed class LockAndNetworkFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true));

    [Fact]
    public void A_link_that_was_left_twice_under_the_lock_connects_again() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();
        await LeaveUntilLocked();
        await _rig.App.Leave();
        await _rig.App.Return();
        await _rig.On<LockViewModel>().Unlock.Run();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Failed);   // the dial at the unlock

        _rig.Machine.Reachable = true;
        await _rig.Tap();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void A_computer_that_connects_while_the_app_is_away_is_the_only_one_after_the_return_and_the_lock_closes_every_link() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        _rig.Gate.PauseAt(FakeStep.Open);
        var tap = _rig.Tap(1);
        await _rig.Gate.Reached(FakeStep.Open);

        await _rig.App.Leave();
        _rig.Gate.Release(FakeStep.Open);
        await tap;
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Idle);
        await _rig.App.Return();
        await _rig.Until(() => _rig.LinkPhaseOf(1) == LinkPhase.Connected, clock: true);
        var afterReturn = _rig.LinkPhaseOf(0);
        await LeaveUntilLocked();

        Assert.Equal((LinkPhase.Idle, LinkPhase.Idle, LinkPhase.Idle), (afterReturn, _rig.LinkPhaseOf(0), _rig.LinkPhaseOf(1)));
    });

    [Fact]
    public void A_second_change_of_network_during_a_dial_makes_one_more_after_it() => _rig.Run(async () =>
    {
        await DialRunsAfterAChangedNetwork();

        _rig.System.ChangeNetwork();
        _rig.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.TimedOut, "connect timed out"));
        _rig.Gate.Release(FakeStep.Open);

        _ = await _rig.Until<HomeViewModel>(clock: true);
    });

    [Fact]
    public void A_computer_the_person_disconnected_is_not_dialled_at_the_unlock_or_a_return() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        await _rig.App.Session.Stop();
        var opens = _rig.Transport.Opens;

        await LeaveUntilLocked();
        await _rig.On<LockViewModel>().Unlock.Run();
        await _rig.App.Leave();
        await _rig.App.Return();

        // why: the link decides in the call whether a dial follows, so there is nothing to wait for
        Assert.Equal((false, opens), (_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending, _rig.Transport.Opens));
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });

    [Fact]
    public void A_dial_that_the_lock_ended_is_made_again_at_the_unlock() => _rig.Run(async () =>
    {
        await DialRunsAfterAChangedNetwork();

        await LeaveUntilLocked();
        _rig.Gate.Release(FakeStep.Open);
        await _rig.On<LockViewModel>().Unlock.Run();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void An_unlock_that_ends_after_the_app_left_again_dials_nothing() => _rig.Run(async () =>
    {
        using var release = new ManualResetEventSlim();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancel = TestContext.Current.CancellationToken;
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();

        // The dial after the changed network is held inside its first read, so the lock's close has to wait for it.
        var held = 0;
        _rig.Secrets.Reading = () =>
        {
            if (Interlocked.Exchange(ref held, 1) == 0)
            {
                _ = reading.TrySetResult();
                release.Wait(cancel);
            }
        };
        _rig.Machine.Reachable = true;
        _rig.System.ChangeNetwork();
        await reading.Task;
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        var locked = _rig.App.Return();
        var unlocked = _rig.On<LockViewModel>().Unlock.Run();
        await _rig.App.Leave();
        var opens = _rig.Transport.Opens;

        release.Set();
        await locked;
        await unlocked;
        _rig.Clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(100, cancel);

        Assert.Equal((opens, LinkPhase.Idle), (_rig.Transport.Opens, _rig.LinkPhaseOf(0)));
    });

    [Fact]
    public void A_computer_whose_link_ended_does_not_keep_the_next_one_from_being_told() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        _ = await _rig.Until<HomeViewModel>();
        _rig.Http.RevokeAll();
        _rig.System.ChangeNetwork();
        await (await _rig.Until<FailureViewModel>(clock: true)).Back.Run();
        await _rig.Paired(PhoneRig.Work);
        _rig.Machine.Reachable = false;
        await _rig.Tap(1);
        _ = await _rig.Until<FailureViewModel>();

        _rig.Machine.Reachable = true;
        _rig.System.ChangeNetwork();

        await _rig.Until(() => _rig.LinkPhaseOf(1) == LinkPhase.Connected, clock: true);
    });

    [Fact]
    public void A_cancelled_tap_on_a_second_computer_does_not_keep_the_first_from_being_told() => _rig.Run(async () =>
    {
        await ConnectedThenTheOtherPicked();
        _rig.Gate.PauseAt(FakeStep.Open);
        var tap = _rig.Tap(1);
        await _rig.Gate.Reached(FakeStep.Open);
        await _rig.On<ConnectingViewModel>().Cancel.Run();
        _rig.Gate.Release(FakeStep.Open);
        await tap;

        await UnlockWithoutNetworkThenTheNetworkComes();
    });

    [Fact]
    public void A_second_computer_that_was_off_does_not_keep_the_first_from_being_told() => _rig.Run(async () =>
    {
        await ConnectedThenTheOtherPicked();
        _rig.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.TimedOut, "connect timed out"));
        await _rig.Tap(1);
        _ = await _rig.Until<FailureViewModel>();

        await UnlockWithoutNetworkThenTheNetworkComes();
    });

    [Fact]
    public void A_computer_whose_key_could_not_be_removed_is_not_dialled_by_a_changed_network() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        _rig.Machine.Reachable = false;
        await _rig.On<RemoveComputerViewModel>().Remove.Run();
        _rig.Machine.Reachable = true;
        _rig.Gate.PauseAt(FakeStep.Open);   // a dial, if one is made, stays pending

        _rig.System.ChangeNetwork();

        Assert.False(_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending);
    });

    [Fact]
    public void A_first_dial_that_fails_after_the_app_left_is_not_made_again_off_the_screen() => _rig.Run(async () =>
    {
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        _rig.Gate.PauseAt(FakeStep.Open);
        var tap = _rig.Tap();
        await _rig.Gate.Reached(FakeStep.Open);
        await _rig.App.Leave();
        _rig.Gate.Release(FakeStep.Open);
        await tap;
        var opens = _rig.Transport.Opens;

        _rig.Machine.Reachable = true;
        _rig.Gate.PauseAt(FakeStep.Open);   // a dial, if one is made, stays pending
        _rig.System.ChangeNetwork();

        // why: the link decides in the call whether a dial follows, so there is nothing to wait for
        Assert.Equal((false, opens), (_rig.App.Session.LinkOf(PhoneRig.Studio.Id)!.IsDialPending, _rig.Transport.Opens));
    });

    [Fact]
    public void After_a_return_to_one_computer_a_tap_on_the_other_connects() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        await _rig.Tap(1);
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.Tap();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected && _rig.LinkPhaseOf(1) == LinkPhase.Idle);
        await _rig.App.Leave();
        await _rig.App.Return();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);

        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.Tap(1);

        await _rig.Until(() => _rig.LinkPhaseOf(1) == LinkPhase.Connected, clock: true);
    });

    // Studio couldn't be reached, the network changed, and the dial that followed stands at the open.
    private async Task DialRunsAfterAChangedNetwork()
    {
        await _rig.Paired(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();
        _rig.Machine.Reachable = true;
        _rig.Gate.PauseAt(FakeStep.Open);
        _rig.System.ChangeNetwork();
        await _rig.Gate.Reached(FakeStep.Open);
    }

    // Studio is connected and the person went back to the list to pick the other computer.
    private async Task ConnectedThenTheOtherPicked()
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
    }

    private async Task UnlockWithoutNetworkThenTheNetworkComes()
    {
        await LeaveUntilLocked();
        _rig.Machine.Reachable = false;
        await _rig.On<LockViewModel>().Unlock.Run();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Reconnecting, clock: true);   // the unlock dialled the first

        _rig.Machine.Reachable = true;
        _rig.System.ChangeNetwork();

        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected, clock: true);
    }

    private async Task LeaveUntilLocked()
    {
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        _ = _rig.On<LockViewModel>();
    }
}
