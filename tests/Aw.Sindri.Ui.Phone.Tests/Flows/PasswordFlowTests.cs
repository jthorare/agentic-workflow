using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The password is in the form and nowhere else, and every way out of the sign-in takes it away.</summary>
[Trait("Lane", "unit")]
public sealed class PasswordFlowTests
{
    private readonly PhoneRig _rig = new();

    [Fact]
    public void It_is_gone_once_the_key_is_on_the_computer_and_was_never_written_anywhere() => _rig.Run(async () =>
    {
        var form = await ToFingerprint();
        Assert.NotEmpty(form.Password);
        await _rig.On<FingerprintViewModel>().Trust.Run();
        _ = await _rig.Until<HomeViewModel>();
        Gone(form);
        Assert.Contains(_rig.Keys.Of(_rig.Store.Data.Computers[0].Computer.Id).Base64, _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void It_is_gone_while_the_key_is_still_being_added() => _rig.Run(async () =>
    {
        var form = await ToFingerprint();
        _rig.Gate.PauseAt(FakeStep.Run);
        var trust = _rig.On<FingerprintViewModel>().Trust.Run();
        await _rig.Gate.Reached(FakeStep.Run);
        await _rig.Until(() => form.Password.Length == 0);
        _rig.Gate.Release(FakeStep.Run);
        await trust;
    });

    [Fact]
    public void It_is_gone_when_the_sign_in_failed_and_the_form_comes_back_with_the_rest() => _rig.Run(async () =>
    {
        var form = await ToFingerprint();
        _rig.Machine.Password = "another";
        await _rig.On<FingerprintViewModel>().Trust.Run();
        var failure = await _rig.Until<FailureViewModel>();
        Assert.Equal("That password didn't work", failure.Title);
        Gone(form);
        await failure.Buttons[0].Tap.Run();
        Filled(await _rig.Until<ComputerFormViewModel>());
    });

    [Fact]
    public void It_is_gone_when_the_computer_could_not_be_reached_and_try_again_asks_for_it() => _rig.Run(async () =>
    {
        _rig.Machine.Reachable = false;
        var form = await _rig.Form();
        await form.Submit.Run();
        var failure = await _rig.Until<FailureViewModel>();
        Gone(form);
        await failure.Buttons[0].Tap.Run();
        Filled(await _rig.Until<ComputerFormViewModel>());
    });

    [Fact]
    public void No_key_goes_to_the_computer_while_the_phone_can_t_save_that_it_goes() => _rig.Run(async () =>
    {
        _ = await ToFingerprint();
        _rig.Store.Full = true;

        await _rig.On<FingerprintViewModel>().Trust.Run();

        var failure = await _rig.Until<FailureViewModel>();
        Assert.Equal("This phone couldn't save", failure.Title);
        Assert.DoesNotContain(_rig.Keys.Of(_rig.Store.Data.Computers[0].Computer.Id).Base64, _rig.Machine.AuthorizedKeys ?? string.Empty, StringComparison.Ordinal);
    });

    [Fact]
    public void Cancel_on_the_form_forgets_it_and_saves_nothing() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        await form.Cancel.Run();
        _ = _rig.On<ComputersViewModel>();
        Gone(form);
        Assert.Empty(_rig.Store.Writes);
    });

    [Fact]
    public void Cancel_while_it_connects_forgets_it() => _rig.Run(async () =>
    {
        _rig.Gate.PauseAt(FakeStep.Open);
        var form = await _rig.Form();
        var dial = form.Submit.Run();
        await _rig.Gate.Reached(FakeStep.Open);
        await (await _rig.Until<ConnectingViewModel>()).Cancel.Run();
        await dial;
        Gone(form);
    });

    [Fact]
    public void A_fingerprint_that_does_not_match_forgets_it_and_nothing_was_sent() => _rig.Run(async () =>
    {
        var form = await ToFingerprint();
        await _rig.On<FingerprintViewModel>().Stop.Run();
        _ = _rig.On<ComputersViewModel>();
        Gone(form);
        Assert.Equal(0, _rig.Transport.PasswordUses);
    });

    [Fact]
    public void Leaving_the_app_forgets_it_and_the_form_comes_back_with_the_rest() => _rig.Run(async () =>
    {
        var form = await ToFingerprint();
        await _rig.App.Leave();
        Gone(form);
        await _rig.App.Return();
        Filled(_rig.On<ComputerFormViewModel>());
        Assert.Equal(0, _rig.Transport.PasswordUses);
    });

    [Fact]
    public void Leaving_the_app_from_the_form_itself_forgets_it_too() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        await _rig.App.Leave();
        Gone(form);
        await _rig.App.Return();
        Filled(_rig.On<ComputerFormViewModel>());
    });

    [Fact]
    public void The_lock_forgets_it() => _rig.Run(async () =>
    {
        var form = await ToFingerprint();
        await _rig.App.Leave();
        _rig.Clock.Advance(TimeSpan.FromMinutes(6));
        await _rig.App.Return();
        await _rig.On<LockViewModel>().Unlock.Run();
        Gone(form);
        Filled(await _rig.Until<ComputerFormViewModel>());
    });

    [Fact]
    public void Using_a_key_instead_forgets_it() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        await form.UseKey.Run();
        _ = await _rig.Until<KeyLineViewModel>();
        Gone(form);
    });

    private async Task<ComputerFormViewModel> ToFingerprint()
    {
        var form = await _rig.Form();
        await form.Submit.Run();
        _ = await _rig.Until<FingerprintViewModel>();
        return form;
    }

    private void Gone(ComputerFormViewModel form)
    {
        Assert.Empty(form.Password);
        Assert.DoesNotContain(new FakeComputer().Password, _rig.Everything(), StringComparison.Ordinal);
    }

    private static void Filled(ComputerFormViewModel form) =>
        Assert.Equal(("studio-mac", "studio-mac.local", "joi", "22", string.Empty), (form.Name, form.Host, form.User, form.Port, form.Password));
}
