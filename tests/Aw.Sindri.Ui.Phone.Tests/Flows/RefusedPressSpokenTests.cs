using Aw.Kernel.Testing;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A press that is refused again shows the same words, so each press speaks them itself (issue 7225).</summary>
[Trait("Lane", "unit")]
public sealed class RefusedPressSpokenTests
{
    [Fact]
    public void Each_refused_press_of_the_computer_form_is_spoken()
    {
        var rig = new PhoneRig();
        rig.Run(async () =>
        {
            await rig.On<ComputersViewModel>().Add.Run();
            var form = rig.On<ComputerFormViewModel>();
            await form.Submit.Run();
            await form.UseKey.Run();
        });

        Assert.Equal([(PhoneLabels.NameMissing, true), (PhoneLabels.NameMissing, true)], rig.System.Announced);
    }

    [Fact]
    public void Each_refused_copy_of_the_key_line_is_spoken()
    {
        var rig = new PhoneRig();
        rig.Run(async () =>
        {
            await (await rig.Form()).UseKey.Run();
            var key = await rig.Until<KeyLineViewModel>();
            rig.Clipboard.Refuse = true;
            await key.Copy.Run();
            await key.Copy.Run();
        });

        Assert.Equal([(PhoneLabels.CopyRefused, true), (PhoneLabels.CopyRefused, true)], rig.System.Announced);
    }

    [Fact]
    public void Each_refused_removal_is_spoken()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch));
        string? why = null;
        rig.Run(async () =>
        {
            await rig.Known(PhoneRig.Studio);
            rig.Secrets.Refuses = true;
            await rig.On<ComputersViewModel>().ToggleEdit.Run();
            await rig.Tap();
            await rig.On<ComputerFormViewModel>().Remove.Run();
            var remove = rig.On<RemoveComputerViewModel>();
            await remove.RemoveHereOnly.Run();
            await remove.RemoveHereOnly.Run();
            why = remove.Problem;
        });

        Assert.NotNull(why);
        Assert.Equal([(why, true), (why, true)], rig.System.Announced);
    }

    // why: the problem names the computer, and the person left the page that asked
    [Fact]
    public void A_removal_that_ends_after_Cancel_is_not_spoken()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        RemoveComputerViewModel? page = null;
        rig.Run(async () =>
        {
            var waiting = await Removing(rig);
            page = waiting.Page;
            var cancel = page.Cancel.Run();
            rig.Gate.Release(FakeStep.Open);
            await cancel;
            await waiting.Removal;
        });

        Assert.NotNull(page!.Problem);
        Assert.Empty(rig.System.Announced);
    }

    [Fact]
    public void A_removal_that_ends_under_the_lock_is_not_spoken()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true));
        RemoveComputerViewModel? page = null;
        rig.Run(async () =>
        {
            var waiting = await Removing(rig);
            page = waiting.Page;
            await rig.App.Leave();
            rig.Clock.Advance(TimeSpan.FromMinutes(5));
            var back = rig.App.Return();
            rig.Gate.Release(FakeStep.Open);
            await back;
            await waiting.Removal;
        });

        Assert.NotNull(page!.Problem);
        Assert.Empty(rig.System.Announced);
    }

    // why: the person left the page that asked before the owner check answered
    [Fact]
    public void A_refused_lock_change_that_ends_after_Back_is_not_spoken()
    {
        var rig = new PhoneRig();
        LockSettingsViewModel? page = null;
        rig.Run(async () =>
        {
            var (settings, change) = await Changing(rig);
            page = settings;
            await settings.Back.Run();
            rig.Lock.Waits!.SetResult(false);
            await change;
        });

        Assert.NotNull(page!.Problem);
        Assert.Empty(rig.System.Announced);
    }

    [Fact]
    public void A_refused_lock_change_that_ends_under_the_lock_is_not_spoken()
    {
        var rig = new PhoneRig();
        LockSettingsViewModel? page = null;
        rig.Run(async () =>
        {
            var (settings, change) = await Changing(rig);
            page = settings;
            await rig.App.Leave();
            rig.Clock.Advance(TimeSpan.FromMinutes(5));
            await rig.App.Return();
            rig.Lock.Waits!.SetResult(false);
            await change;
        });

        Assert.NotNull(page!.Problem);
        Assert.Empty(rig.System.Announced);
    }

    // the lock page, with a change that waits for the owner check
    private static async Task<(LockSettingsViewModel Page, Task Change)> Changing(PhoneRig rig)
    {
        await rig.On<ComputersViewModel>().OpenLock.Run();
        var page = rig.On<LockSettingsViewModel>();
        rig.Lock.Waits = new TaskCompletionSource<bool>();
        return (page, page.Toggle.Run());
    }

    // the remove page, with a removal that waits for the computer
    private static async Task<(RemoveComputerViewModel Page, Task Removal)> Removing(PhoneRig rig)
    {
        await rig.Known(PhoneRig.Studio);
        await rig.On<ComputersViewModel>().ToggleEdit.Run();
        await rig.Tap();
        await rig.On<ComputerFormViewModel>().Remove.Run();
        var page = rig.On<RemoveComputerViewModel>();
        rig.Gate.PauseAt(FakeStep.Open, once: true);
        var removal = page.Remove.Run();
        await rig.Gate.Reached(FakeStep.Open);
        return (page, removal);
    }
}
