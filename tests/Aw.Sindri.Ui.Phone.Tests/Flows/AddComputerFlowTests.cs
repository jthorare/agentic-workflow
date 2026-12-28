using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class AddComputerFlowTests
{
    private readonly PhoneRig _rig = new();

    [Fact]
    public void Adding_a_computer_asks_about_the_fingerprint_before_the_password_leaves_and_ends_connected() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        await form.Submit.Run();
        var question = await _rig.Until<FingerprintViewModel>();
        Assert.Equal(0, _rig.Transport.PasswordUses);
        Assert.False(question.IsChanged);

        await question.Trust.Run();
        var home = await _rig.Until<HomeViewModel>();
        Assert.True(home.IsLive);
        Assert.Equal(1, _rig.Transport.PasswordUses);
        Assert.Equal(1, _rig.Machine.PairsMinted);
        var saved = Assert.Single(_rig.Store.Data.Computers);
        Assert.Equal(("studio-mac", true), (saved.Computer.Name, saved.HasKey));
        Assert.Equal(_rig.Clock.GetUtcNow(), saved.LastConnected);
    });

    [Fact]
    public void A_pasted_ssh_address_fills_the_user_and_the_port_and_connects_to_the_host_in_it() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        form.Host = "ssh ana@studio-mac.local -p 2222";
        Assert.Equal(("ana", "2222"), (form.User, form.Port));
        Assert.Equal("Filled from what you pasted: user ana, host studio-mac.local, port 2222", form.HostNote);
        await form.Submit.Run();
        var typed = Assert.Single(_rig.Store.Data.Computers).Computer;
        Assert.Equal(("studio-mac.local", "ana", 2222), (typed.Host, typed.User, typed.Port));
    });

    [Theory]
    [InlineData("", "studio-mac.local", "joi", "22", "Give the computer a name.")]
    [InlineData("mac", "", "joi", "22", "Type the host name or address only, such as studio-mac.local.")]
    [InlineData("mac", "ssh://joi:@studio-mac.local", "joi", "22", "Type the host name or address only, such as studio-mac.local.")]
    [InlineData("mac", "-oProxyCommand=x", "joi", "22", "Type the host name or address only, such as studio-mac.local.")]
    [InlineData("mac", "studio-mac.local", "", "22", "Type the login name you use on the computer.")]
    [InlineData("mac", "studio-mac.local", "joi", "0", "The port is a number from 1 to 65535.")]
    [InlineData("mac", "studio-mac.local", "joi", "ssh", "The port is a number from 1 to 65535.")]
    public void A_field_that_cannot_work_is_said_and_nothing_is_saved_or_dialled(string name, string host, string user, string port, string problem) => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        (form.Name, form.Host, form.User, form.Port) = (name, host, user, port);
        await form.Submit.Run();
        Assert.Equal(problem, form.Problem);
        Assert.Empty(_rig.Store.Writes);
        Assert.Equal(0, _rig.Transport.Opens);
    });

    [Theory]
    [InlineData(253, null)]
    [InlineData(254, "Type the host name or address only, such as studio-mac.local.")]
    public void The_host_length_limit_reports_the_host_field(int length, string? problem) => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        form.Host = new string('a', length);
        await form.Submit.Run();
        Assert.Equal(problem, form.Problem);
    });

    [Fact]
    public void An_empty_password_is_said() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        form.Password = string.Empty;
        await form.Submit.Run();
        Assert.Equal("Type the computer's password.", form.Problem);
    });

    [Fact]
    public void A_computer_that_takes_no_passwords_leads_to_the_key_line_and_connects_with_it() => _rig.Run(async () =>
    {
        _rig.Machine.PasswordsAllowed = false;
        await (await _rig.Form()).Submit.Run();
        await (await _rig.Until<FingerprintViewModel>()).Trust.Run();
        var failure = await _rig.Until<FailureViewModel>();
        Assert.Equal("studio-mac only takes keys", failure.Title);

        await failure.Buttons[0].Tap.Run();
        var key = await _rig.Until<KeyLineViewModel>();
        Assert.StartsWith("ssh-ed25519 ", key.Line, StringComparison.Ordinal);
        await key.Copy.Run();
        Assert.Equal((key.Line, "Copied"), (_rig.Clipboard.Text, key.CopyLabel));

        _rig.Machine.AuthorizedKeys = key.Line + "\n";
        await key.Connect.Run();
        Assert.True((await _rig.Until<HomeViewModel>()).IsLive);
        Assert.Equal(1, _rig.Transport.PasswordUses);
    });

    [Fact]
    public void A_second_tap_while_it_connects_does_nothing() => _rig.Run(async () =>
    {
        _rig.Gate.PauseAt(FakeStep.Open);
        var form = await _rig.Form();
        var first = form.Submit.Run();
        await _rig.Gate.Reached(FakeStep.Open);
        await form.Submit.Run();
        _rig.Gate.Release(FakeStep.Open);
        await first;
        Assert.Equal(1, _rig.Transport.Opens);
    });

    [Fact]
    public void Connecting_shows_its_steps_and_cancel_goes_back_to_the_list() => _rig.Run(async () =>
    {
        var form = await _rig.Form();
        _rig.Gate.PauseAt(FakeStep.Open);
        var dial = form.Submit.Run();
        await _rig.Gate.Reached(FakeStep.Open);
        var connecting = await _rig.Until<ConnectingViewModel>();
        Assert.True(connecting.Steps[0].IsNow);
        await connecting.Cancel.Run();
        await dial;
        _ = _rig.On<ComputersViewModel>();
        Assert.Equal(LinkPhase.Idle, _rig.LinkPhaseOf(0));
    });
}
