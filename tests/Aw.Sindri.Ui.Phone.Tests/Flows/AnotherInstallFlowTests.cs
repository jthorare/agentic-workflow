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
    public void Its_button_takes_the_key_off_through_the_remove_screen() => Flow(async () =>
    {
        var failure = await ChangedAfterPassword();
        await Assert.Single(failure.Buttons, static b => b.Label == RemoveLabel).Tap.Run();
        var remove = _rig.On<RemoveComputerViewModel>();
        Assert.True(remove.AlsoKey);
        await remove.Remove.Run();
        Assert.Empty(_rig.Store.Data.Computers);
        Assert.DoesNotContain("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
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
