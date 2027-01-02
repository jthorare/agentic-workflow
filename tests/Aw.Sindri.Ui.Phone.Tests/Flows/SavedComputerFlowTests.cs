using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class SavedComputerFlowTests
{
    private PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true, LastConnected: KnownInstants.Epoch.AddDays(-1)));

    [Fact]
    public void Edit_saves_the_new_address_and_keeps_the_computer() => _rig.Run(async () =>
    {
        Assert.Equal("joi@studio-mac.local, last connected yesterday", _rig.On<ComputersViewModel>().Rows[0].Spoken.Split(", ", 2)[1]);
        var form = await Edit();
        form.Host = "10.0.0.12";
        await form.Submit.Run();
        Assert.Equal("joi@10.0.0.12, last connected yesterday", _rig.On<ComputersViewModel>().Rows[0].Spoken.Split(", ", 2)[1]);
        Assert.Equal(PhoneRig.Studio.Id, Assert.Single(_rig.Store.Data.Computers).Computer.Id);
        Assert.Equal(0, _rig.Transport.Opens);
    });

    [Fact]
    public void Removing_a_computer_takes_the_key_line_and_the_stored_secrets_with_it() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await (await Edit()).Remove.Run();
        var remove = _rig.On<RemoveComputerViewModel>();
        Assert.True(remove.AlsoKey);
        await remove.Remove.Run();
        Assert.True(_rig.On<ComputersViewModel>().IsEmpty);
        Assert.DoesNotContain("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
        Assert.Equal(StoredLink.Empty, await _rig.Secrets.Load(PhoneRig.Studio.Id, CancellationToken.None));
    });

    [Fact]
    public void A_computer_that_cannot_be_reached_stays_until_the_person_lets_the_key_line_be() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        _rig.Machine.Reachable = false;
        await (await Edit()).Remove.Run();
        var remove = _rig.On<RemoveComputerViewModel>();
        await remove.Remove.Run();
        Assert.Contains("couldn't make sure that its key is gone from studio-mac", remove.Problem, StringComparison.Ordinal);
        _ = Assert.Single(_rig.Store.Data.Computers);
        remove.AlsoKey = false;
        await remove.Remove.Run();
        Assert.Empty(_rig.Store.Data.Computers);
    });

    [Fact]
    public void A_computer_that_never_took_the_key_opens_the_form_instead_of_dialling()
    {
        _rig = new PhoneRig(new SavedComputer(PhoneRig.Studio));
        _rig.Run(async () =>
        {
            await _rig.Tap();
            Assert.Equal(FormMode.Password, _rig.On<ComputerFormViewModel>().Mode);
            Assert.Equal(0, _rig.Transport.Opens);
        });
    }

    private async Task<ComputerFormViewModel> Edit()
    {
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        var form = _rig.On<ComputerFormViewModel>();
        Assert.Equal((FormMode.Edit, false), (form.Mode, form.AsksPassword));
        return form;
    }
}
