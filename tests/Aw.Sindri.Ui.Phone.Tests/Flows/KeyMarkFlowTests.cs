using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>From the moment this phone's key may be on a computer, the app remembers it until that computer says that the key is gone.</summary>
[Trait("Lane", "unit")]
public sealed class KeyMarkFlowTests
{
    private readonly PhoneRig _rig = new();

    [Fact]
    public void A_network_that_drops_after_the_key_was_written_leaves_a_computer_that_may_have_it() => _rig.Run(async () =>
    {
        await DropAfterTheKey();
        await _rig.On<FailureViewModel>().Back.Run();
        var remove = await ToRemove(_rig);
        Assert.True(remove.HasKey);
        Assert.True(remove.AlsoKey);
        await remove.Remove.Run();
        Assert.Empty(_rig.Store.Data.Computers);
        Assert.DoesNotContain("sindri-phone:", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void An_app_that_is_killed_while_the_key_is_written_knows_it_at_the_next_start()
    {
        IReadOnlyList<SavedComputer> kept = [];
        _rig.Run(async () =>
        {
            await ToFingerprint();
            _rig.Gate.PauseAt(FakeStep.Run);
            var trust = _rig.On<FingerprintViewModel>().Trust.Run();
            await _rig.Gate.Reached(FakeStep.Run);
            Assert.DoesNotContain("sindri-phone:", _rig.Machine.AuthorizedKeys ?? string.Empty, StringComparison.Ordinal);
            kept = _rig.Store.Data.Computers;
            _rig.Gate.Release(FakeStep.Run);
            await trust;
        });
        var next = new PhoneRig([.. kept]);
        next.Run(async () => Assert.True((await ToRemove(next)).HasKey));
    }

    [Fact]
    public void A_key_line_that_was_shown_may_have_been_pasted() => _rig.Run(async () =>
    {
        await ShowKeyLine();
        await _rig.On<KeyLineViewModel>().Back.Run();
        Assert.True((await ToRemove(_rig)).HasKey);
    });

    [Fact]
    public void A_computer_that_refuses_the_key_may_still_have_the_line() => _rig.Run(async () =>
    {
        await ShowKeyLine();
        await _rig.On<KeyLineViewModel>().Connect.Run();
        await _rig.On<FingerprintViewModel>().Trust.Run();
        var failure = await _rig.Until<FailureViewModel>();
        Assert.Equal("studio-mac no longer knows this phone", failure.Title);
        await failure.Back.Run();
        var remove = await ToRemove(_rig);
        Assert.True(remove.HasKey);
        await remove.Remove.Run();
        _ = Assert.Single(_rig.Store.Data.Computers);
        Assert.True(remove.LeavesKey);
        Assert.Contains("may still work on studio-mac", remove.KeyPlace, StringComparison.Ordinal);
        Assert.Contains("delete", remove.KeyPlace, StringComparison.Ordinal);
    });

    [Fact]
    public void A_sign_in_that_never_wrote_the_key_leaves_nothing_to_remove() => _rig.Run(async () =>
    {
        await ToFingerprint();
        _rig.Machine.Password = "another";
        await _rig.On<FingerprintViewModel>().Trust.Run();
        await (await _rig.Until<FailureViewModel>()).Back.Run();
        Assert.False((await ToRemove(_rig)).HasKey);
    });

    [Fact]
    public void A_removal_that_was_stopped_is_not_done_because_another_one_began() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        _rig.Gate.PauseAt(FakeStep.Run);
        var first = _rig.App.Session.RemoveKey(PhoneRig.Studio);
        await _rig.Gate.Reached(FakeStep.Run);
        var stop = _rig.App.Session.StopRemoval();
        var second = _rig.App.Session.RemoveKey(PhoneRig.Work);
        Assert.Equal(KeyRemovalText.Stopped, await first);
        await stop;
        await _rig.App.Session.StopRemoval();
        Assert.Equal(KeyRemovalText.Stopped, await second);
        Assert.Contains("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
        Assert.Contains("sindri-phone:work", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    private static async Task<RemoveComputerViewModel> ToRemove(PhoneRig rig)
    {
        await rig.On<ComputersViewModel>().ToggleEdit.Run();
        await rig.Tap();
        await rig.On<ComputerFormViewModel>().Remove.Run();
        return rig.On<RemoveComputerViewModel>();
    }

    private async Task ShowKeyLine()
    {
        var form = await _rig.Form();
        await form.PickKey.Run();
        await form.Submit.Run();
        _ = await _rig.Until<KeyLineViewModel>();
    }

    private async Task ToFingerprint()
    {
        await (await _rig.Form()).Submit.Run();
        _ = await _rig.Until<FingerprintViewModel>();
    }

    private async Task DropAfterTheKey()
    {
        await ToFingerprint();
        _rig.Gate.PauseAt(FakeStep.Run);
        var trust = _rig.On<FingerprintViewModel>().Trust.Run();
        await _rig.Gate.Reached(FakeStep.Run);
        _rig.Transport.FailNextOpen(new SshOpenFailure(SshOpenFailureKind.Unreachable, "no route to host"));
        _rig.Gate.Release(FakeStep.Run);
        await trust;
        _ = await _rig.Until<FailureViewModel>();
        Assert.Contains("sindri-phone:", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    }
}
