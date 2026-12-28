using Aw.Kernel.Testing;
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
}
