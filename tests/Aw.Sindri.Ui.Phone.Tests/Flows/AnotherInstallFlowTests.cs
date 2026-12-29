using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>When another Sindri install answers, the screen says what that computer got from this phone.</summary>
[Trait("Lane", "unit")]
public sealed class AnotherInstallFlowTests
{
    private const string RemoveLabel = "Remove this phone's key";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void After_a_password_sign_in_it_says_that_the_password_and_the_key_got_there() => Flow(async () =>
    {
        var failure = await ChangedAfterPassword();
        Assert.Contains(
            "This phone didn't pair with it. That computer did get your password, and this phone's key was added to it. If it isn't yours, change the password you typed.",
            failure.Lines,
            StringComparer.Ordinal);
    });

    [Fact]
    public void After_a_key_sign_in_it_says_that_no_password_was_sent() => Flow(async () =>
    {
        await SwapInstall();
        await _rig.Tap();
        var failure = await _rig.Until<FailureViewModel>();
        Assert.Contains("This phone didn't pair with it. No password was sent.", failure.Lines, StringComparer.Ordinal);
        Assert.DoesNotContain(failure.Buttons, static b => b.Label == RemoveLabel);
    });

    [Fact]
    public void On_a_later_try_it_says_that_they_may_have_got_there() => Flow(async () =>
    {
        await (await ChangedAfterPassword()).Buttons[0].Tap.Run();
        await _rig.Tap();
        var failure = await _rig.Until<FailureViewModel>();
        Assert.Contains(
            "This phone didn't pair with it. That computer may have got your password, and this phone's key may have been added to it. If it isn't yours, change the password you typed.",
            failure.Lines,
            StringComparer.Ordinal);
        Assert.Contains(failure.Buttons, static b => b.Label == RemoveLabel);
    });

    [Fact]
    public void Its_button_takes_the_key_off_that_computer_and_keeps_the_one_this_phone_knew() => Flow(async () =>
    {
        await TapRemoveKey(await ChangedAfterPassword());
        var done = _rig.On<FailureViewModel>();
        Assert.Equal("This phone's key is off that computer", done.Title);
        Assert.Contains("studio-mac stays in your list. The one this phone knew may still have this phone's key.", done.Lines, StringComparer.Ordinal);
        Assert.DoesNotContain("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
        Assert.Equal(PhoneRig.Studio, Assert.Single(_rig.Store.Data.Computers).Computer);
        await done.Back.Run();
        Assert.True((await ToRemove()).HasKey);
    });

    [Fact]
    public void A_key_that_may_still_be_on_the_other_one_is_named_before_the_computer_leaves_the_list() => Flow(async () =>
    {
        var failure = await ChangedAfterPassword();
        _rig.Machine.Reachable = false;
        await TapRemoveKey(failure);
        var told = _rig.On<FailureViewModel>();
        Assert.Equal("This phone's key may still be on that computer", told.Title);
        Assert.Contains(told.Lines, static l => l.Contains("didn't answer", StringComparison.Ordinal));
        Assert.Contains(told.Lines, static l => l.Contains("~/.ssh/authorized_keys", StringComparison.Ordinal));
        _rig.Machine.Reachable = true;
        await told.Back.Run();
        await StaysAndNames(await ToRemove(), FakeComputer.OtherInstall.Value);
    });

    [Fact]
    public void Stop_while_the_key_is_taken_off_is_not_a_removed_key() => Flow(async () =>
    {
        var failure = await ChangedAfterPassword();
        _rig.Gate.PauseAt(FakeStep.Run);
        var run = Assert.Single(failure.Buttons, static b => b.Label == RemoveLabel).Tap.Run();
        Assert.Equal("Taking this phone's key off", _rig.On<FailureViewModel>().Title);
        await _rig.Gate.Reached(FakeStep.Run);
        await Assert.Single(_rig.On<FailureViewModel>().Buttons).Tap.Run();
        _rig.Gate.Release(FakeStep.Run);
        await run;
        Assert.Equal("This phone's key may still be on that computer", _rig.On<FailureViewModel>().Title);
    });

    [Fact]
    public void Using_the_new_install_still_remembers_the_key_on_the_old_one() => Flow(async () =>
    {
        var failure = await ChangedAfterPassword();
        await failure.Buttons.Single(static b => b.Button.Action == FailureAction.UseNewInstall).Tap.Run();
        await _rig.On<NewInstallViewModel>().Use.Run();

        // why: a send kept for the old install must not reach an agent of the new one
        _ = Assert.Single(_rig.Store.ForgottenCards);
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await StaysAndNames(await ToRemove(), FakeComputer.FirstInstall.Value);
    });

    [Fact]
    public void Trusting_a_new_fingerprint_still_remembers_the_key_behind_the_old_one() => Flow(async () =>
    {
        var old = _rig.Machine.HostKey.Sha256;
        _rig.Machine.HostKey = _rig.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        await _rig.Tap();
        await (await _rig.Until<FailureViewModel>()).Buttons[0].Tap.Run();
        await (await _rig.Until<FingerprintViewModel>()).Trust.Run();
        _ = Assert.Single(_rig.Store.ForgottenCards);
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await StaysAndNames(await ToRemove(), old);
    });

    [Fact]
    public void After_a_host_edit_a_new_fingerprint_names_the_old_host_beside_the_old_fingerprint() => Flow(async () =>
    {
        var old = _rig.Machine.HostKey.Sha256;
        _rig.Machine.HostKey = _rig.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        var form = _rig.On<ComputerFormViewModel>();
        form.Host = "mac.example.com";
        await form.Submit.Run();
        var list = _rig.On<ComputersViewModel>();
        if (list.IsEditing)
        {
            await list.ToggleEdit.Run();
        }

        await _rig.Tap();
        await (await _rig.Until<FailureViewModel>()).Buttons[0].Tap.Run();
        await (await _rig.Until<FingerprintViewModel>()).Trust.Run();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await StaysAndNames(await ToRemove(), $"joi@studio-mac.local with the old fingerprint SHA256:{old}");
    });

    [Fact]
    public void Another_login_name_still_remembers_the_key_under_the_old_one() => Flow(async () =>
    {
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        var form = _rig.On<ComputerFormViewModel>();
        form.User = "build";
        await form.Submit.Run();
        await StaysAndNames(await ToRemove(), "joi@studio-mac.local");
    });

    [Fact]
    public void A_computer_that_connected_since_is_the_right_one_again() => Flow(async () =>
    {
        _rig.Machine.AuthorizedKeys = string.Empty;
        await SignInWithPassword();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.App.Session.StopAll();
        _rig.Machine.Install = FakeComputer.OtherInstall;
        await _rig.Tap();
        Assert.Contains("This phone didn't pair with it. No password was sent.", (await _rig.Until<FailureViewModel>()).Lines, StringComparer.Ordinal);
    });

    private static async Task TapRemoveKey(FailureViewModel failure) => await Assert.Single(failure.Buttons, static b => b.Label == RemoveLabel).Tap.Run();

    // Remove doesn't drop it: the screen names where the key may still be, and only then the person may take it off the phone.
    private async Task StaysAndNames(RemoveComputerViewModel remove, string place)
    {
        await remove.Remove.Run();
        _ = Assert.Single(_rig.Store.Data.Computers);
        Assert.Same(remove, _rig.App.Screen);
        Assert.Contains(place, remove.Problem, StringComparison.Ordinal);
        Assert.True(remove.LeavesKey);
        await remove.RemoveHereOnly.Run();
        Assert.Empty(_rig.Store.Data.Computers);
    }

    private async Task<RemoveComputerViewModel> ToRemove()
    {
        var list = _rig.On<ComputersViewModel>();
        if (!list.IsEditing)
        {
            await list.ToggleEdit.Run();
        }

        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        return _rig.On<RemoveComputerViewModel>();
    }

    private void Flow(Func<Task> flow) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await flow();
    });

    private async Task<FailureViewModel> ChangedAfterPassword()
    {
        await SwapInstall();
        _rig.Machine.AuthorizedKeys = string.Empty;
        await SignInWithPassword();
        return await _rig.Until<FailureViewModel>();
    }

    private async Task SwapInstall()
    {
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.App.Session.StopAll();
        _rig.Machine.Install = FakeComputer.OtherInstall;
    }

    private async Task SignInWithPassword()
    {
        await _rig.Tap();
        await (await _rig.Until<FailureViewModel>()).Buttons[0].Tap.Run();
        var form = await _rig.Until<ComputerFormViewModel>();
        _rig.TypePassword(form);
        await form.Submit.Run();
    }
}
