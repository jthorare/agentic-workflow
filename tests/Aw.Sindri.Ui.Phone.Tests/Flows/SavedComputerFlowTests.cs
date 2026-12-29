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
        Assert.Equal("joi@studio-mac.local · last connected yesterday", _rig.On<ComputersViewModel>().Rows[0].Line);
        var form = await Edit();
        form.Host = "10.0.0.12";
        await form.Submit.Run();
        Assert.Equal("joi@10.0.0.12 · last connected yesterday", _rig.On<ComputersViewModel>().Rows[0].Line);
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

    [Fact]
    public void A_new_name_shows_and_the_connection_stays() => _rig.Run(async () =>
    {
        var form = await EditConnected();
        form.Name = "den mac";
        await form.Submit.Run();

        Assert.Equal((LinkPhase.Connected, 0), (_rig.LinkPhaseOf(0), _rig.Transport.SessionsDisposed));
        var list = _rig.On<ComputersViewModel>();
        Assert.Equal("den mac", Assert.Single(list.Rows).Name);
        if (list.IsEditing)
        {
            await list.ToggleEdit.Run();
        }

        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        Assert.Equal(("den mac", true, 1), (home.Name, home.IsLive, _rig.Transport.Opens));
    });

    [Theory]
    [InlineData("10.0.0.12", "22")]
    [InlineData("studio-mac.local", "2222")]
    public void A_new_host_or_port_ends_the_connection_and_checks_the_host_key_again(string host, string port) => _rig.Run(async () =>
    {
        var form = await EditConnected();
        (form.Host, form.Port) = (host, port);
        await SaveAndSeeItEnd(form);

        await _rig.Tap();

        Assert.Equal("studio-mac's fingerprint changed", (await _rig.Until<FailureViewModel>()).Title);
        Assert.Equal((2, 1), (_rig.Transport.Opens, _rig.Transport.SessionsOpened));
    });

    [Fact]
    public void A_new_user_ends_the_connection_and_the_password_waits_for_the_host_key() => _rig.Run(async () =>
    {
        var form = await EditConnected();
        form.User = "ana";
        await SaveAndSeeItEnd(form);

        // The key is in the old account, so the form asks for the password.
        await _rig.Tap();
        var again = await _rig.Until<ComputerFormViewModel>();
        _rig.TypePassword(again);
        await again.Submit.Run();

        Assert.Equal("studio-mac's fingerprint changed", (await _rig.Until<FailureViewModel>()).Title);
        Assert.Equal((0, 1), (_rig.Transport.PasswordUses, _rig.Transport.SessionsOpened));
    });

    [Fact]
    public void A_renamed_computer_that_shows_another_host_key_is_not_signed_in_to() => _rig.Run(async () =>
    {
        var form = await EditConnected();
        form.Name = "den mac";
        await form.Submit.Run();

        _rig.Machine.HostKey = _rig.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        _rig.Transport.Drop();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Failed, clock: true);

        Assert.Equal(1, _rig.Transport.SessionsOpened);
    });

    // Saves the form, waits for the old session to end, shows the computer another host key and leaves the list's edit mode.
    private async Task SaveAndSeeItEnd(ComputerFormViewModel form)
    {
        await form.Submit.Run();
        await _rig.Until(() => _rig.Transport.SessionsDisposed == 1);
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
        _rig.Machine.HostKey = _rig.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        var list = _rig.On<ComputersViewModel>();
        if (list.IsEditing)
        {
            await list.ToggleEdit.Run();
        }
    }

    private async Task<ComputerFormViewModel> EditConnected()
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        return await Edit();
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
