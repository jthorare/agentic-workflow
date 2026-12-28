using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A tap met by the dial that a return or an unlock makes by itself, and a removal that ends late.</summary>
public sealed partial class NoticeTapFlowTests
{
    [Fact]
    public void A_tap_after_an_unlock_waits_for_the_dial_that_is_under_way()
    {
        _rig.Store.Data = _rig.Store.Data with { LockOn = true };
        _rig.Run(async () =>
        {
            var note = await Install();
            await _rig.Tap();
            var home = await _rig.Until<HomeViewModel>();
            await _rig.Until(() => home.IsLive);
            await _rig.App.Leave();
            _rig.Clock.Advance(TimeSpan.FromHours(1));
            await _rig.App.Return();
            var locked = _rig.On<LockViewModel>();

            await TapWhileTheDialReadsTheKeychain(note, () => locked.Unlock.Run());

            _ = await OnNeedsYou();
        });
    }

    [Fact]
    public void A_tap_after_a_return_leaves_the_dial_that_is_under_way() => _rig.Run(async () =>
    {
        var note = await Install();
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => home.IsLive);
        _rig.Machine.Reachable = false;
        _rig.Transport.Drop();
        await _rig.Until(() => home.CanRetry, clock: true);
        await _rig.App.Leave();
        _rig.Machine.Reachable = true;

        await TapWhileTheDialReadsTheKeychain(note, () => _rig.App.Return());

        _ = await OnNeedsYou();
    });

    [Fact]
    public void A_tap_whose_dial_failed_opens_nothing_on_a_later_visit() => _rig.Run(async () =>
    {
        var note = await Install();
        _rig.Machine.Reachable = false;
        await _rig.Tap();
        _ = await _rig.Until<FailureViewModel>();
        await _rig.App.Leave();
        await TapWhileTheDialReadsTheKeychain(note, () => _rig.App.Return());
        await _rig.Until(() => !_rig.App.Session.IsDialPending(PhoneRig.Studio.Id), clock: true);
        _ = _rig.On<FailureViewModel>();
        await _rig.App.Leave();
        _rig.Machine.Reachable = true;

        await _rig.App.Return();

        var home = await _rig.Until<HomeViewModel>(clock: true);
        await _rig.Until(() => home.IsLive);
        Assert.Equal(home.Pages[0].Label, home.Tab);
    });

    [Fact]
    public void A_removal_that_ends_late_leaves_the_person_on_the_other_computer() => _rig.Run(async () =>
    {
        _rig.Store.Data = _rig.Store.Data with { Computers = [new SavedComputer(PhoneRig.Studio, HasKey: true), new SavedComputer(PhoneRig.Work, HasKey: true)] };
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        var remove = _rig.On<RemoveComputerViewModel>();
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = _rig.Transport.Current;
        _rig.Transport.HoldDispose = closed.Task;
        var removal = remove.RemoveHereOnly.Run();
        await _rig.Until(() => session.Disposed);

        await remove.Cancel.Run();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap(1);
        var other = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => other.IsLive);
        closed.SetResult();
        await removal;

        Assert.Same(other, _rig.App.Screen);
        Assert.Equal(PhoneRig.Work.Id, Assert.Single(_rig.Store.Data.Computers).Computer.Id);
    });

    // Makes the app come back, holds the dial it makes by itself where that reads the keychain, and taps then.
    private async Task TapWhileTheDialReadsTheKeychain(string note, Func<Task> comeBack)
    {
        var ui = Environment.CurrentManagedThreadId;
        var stop = TestContext.Current.CancellationToken;
        using var reached = new ManualResetEventSlim();
        using var held = new ManualResetEventSlim();
        _rig.Secrets.Reading = () =>
        {
            if (Environment.CurrentManagedThreadId != ui)
            {
                reached.Set();
                held.Wait(stop);
            }
        };
        try
        {
            await comeBack();
            await _rig.Until(() => reached.IsSet, clock: true);

            await _rig.App.Tapped(note);
        }
        finally
        {
            _rig.Secrets.Reading = null;
            held.Set();
        }
    }
}
