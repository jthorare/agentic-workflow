using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>Only the computer's own word that the line is gone takes a computer off the list. Every other end keeps it, says why and can be tried again.</summary>
[Trait("Lane", "unit")]
public sealed class RemoveKeyFlowTests
{
    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    [Fact]
    public void A_changed_fingerprint_is_not_a_removed_key() => Flow(async remove =>
    {
        _rig.Machine.HostKey = _rig.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        await remove.Remove.Run();
        Stays(remove, "another fingerprint");
        Assert.Equal(0, _rig.Transport.SessionsOpened);
    });

    [Fact]
    public void A_fingerprint_the_phone_never_trusted_is_not_a_removed_key() => Flow(async remove =>
    {
        await _rig.Secrets.Remove(PhoneRig.Studio.Id, CancellationToken.None);
        await remove.Remove.Run();
        Stays(remove, "fingerprint");
    });

    [Fact]
    public void A_dropped_link_is_not_a_removed_key() => Flow(async remove =>
    {
        _rig.Gate.PauseAt(FakeStep.Run);
        var run = remove.Remove.Run();
        await _rig.Gate.Reached(FakeStep.Run);
        _rig.Transport.Drop();
        _rig.Gate.Release(FakeStep.Run);
        await run;
        Stays(remove, "connection lost");
    });

    [Fact]
    public void A_step_that_gives_up_is_not_a_removed_key() => Flow(async remove =>
    {
        _rig.Transport.ThrowOnOpen = new OperationCanceledException("no answer in 15 seconds");
        await remove.Remove.Run();
        Stays(remove, "no answer in 15 seconds");
    });

    [Fact]
    public void A_key_that_is_in_another_place_is_not_a_removed_key() => Flow(async remove =>
    {
        _rig.Machine.AuthorizedKeys = _rig.Machine.AuthorizedKeys?.Replace("sindri-phone:studio", "by-hand", StringComparison.Ordinal);
        await remove.Remove.Run();
        Stays(remove, "isn't in ~/.ssh/authorized_keys");
    });

    [Fact]
    public void Cancel_during_disconnect_keeps_the_key_and_the_computer() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Tap();
        await (await _rig.Until<HomeViewModel>()).OpenComputers.Run();
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        var remove = _rig.On<RemoveComputerViewModel>();
        _rig.Gate.PauseAt(FakeStep.HttpCheckInFlight);
        await _rig.Until(() => _rig.Gate.Reached(FakeStep.HttpCheckInFlight).IsCompleted, clock: true);

        var run = remove.Remove.Run();
        var cancel = remove.Cancel.Run();
        _rig.Gate.Release(FakeStep.HttpCheckInFlight);
        await Task.WhenAll(run, cancel);

        Assert.Contains("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
        _ = Assert.Single(_rig.Store.Data.Computers);
    });

    [Fact]
    public void Cancel_while_the_key_is_removed_keeps_the_computer() => Flow(async remove =>
    {
        _rig.Gate.PauseAt(FakeStep.Run);
        var run = remove.Remove.Run();
        await _rig.Gate.Reached(FakeStep.Run);
        await remove.Cancel.Run();
        _rig.Gate.Release(FakeStep.Run);
        await run;
        _ = _rig.On<ComputersViewModel>();
        _ = Assert.Single(_rig.Store.Data.Computers);
    });

    [Fact]
    public void A_link_that_is_closed_meanwhile_is_not_a_removed_key() => Flow(async remove =>
    {
        _rig.Gate.PauseAt(FakeStep.Run);
        var run = remove.Remove.Run();
        await _rig.Gate.Reached(FakeStep.Run);
        await _rig.App.Session.Disconnect(PhoneRig.Studio.Id);
        _rig.Gate.Release(FakeStep.Run);
        await run;
        Stays(remove, "stopped before the computer answered");
    });

    [Fact]
    public void The_same_button_tries_again_and_then_the_computer_is_gone() => Flow(async remove =>
    {
        _rig.Machine.Reachable = false;
        await remove.Remove.Run();
        Stays(remove, "didn't answer");
        _rig.Machine.Reachable = true;
        await remove.Remove.Run();
        Assert.Empty(_rig.Store.Data.Computers);
        Assert.DoesNotContain("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void Removing_it_from_the_phone_only_is_offered_after_a_failure_and_says_the_key_stays_and_where() => Flow(async remove =>
    {
        Assert.False(remove.LeavesKey);
        _rig.Machine.Reachable = false;
        await remove.Remove.Run();
        Assert.True(remove.LeavesKey);
        Assert.Contains("may still work on studio-mac", remove.KeyPlace, StringComparison.Ordinal);
        Assert.Contains("sindri-phone:studio", remove.KeyPlace, StringComparison.Ordinal);
        Assert.Contains("~/.ssh/authorized_keys", remove.KeyPlace, StringComparison.Ordinal);
        await remove.RemoveHereOnly.Run();
        Assert.Empty(_rig.Store.Data.Computers);
        Assert.Contains("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void Turning_the_switch_off_says_that_the_key_stays() => Flow(remove =>
    {
        var told = new List<string?>();
        remove.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        remove.AlsoKey = false;
        Assert.True(remove.LeavesKey);
        Assert.Contains(nameof(remove.LeavesKey), told, StringComparer.Ordinal);
        return Task.CompletedTask;
    });

    // why: the computer whose key is being removed isn't up, and a pick closes a first one that isn't (issue 6310)
    [Fact]
    public void Picking_another_computer_does_not_stop_the_removal() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.Known(PhoneRig.Work);
        var session = _rig.App.Session;
        session.Pick(PhoneRig.Studio);
        _rig.Gate.PauseAt(FakeStep.Open, once: true);
        var removing = session.RemoveKey(PhoneRig.Studio);
        await _rig.Gate.Reached(FakeStep.Open);

        session.Pick(PhoneRig.Work);
        await session.Connect();
        _rig.Gate.Release(FakeStep.Open);

        Assert.Null(await removing.WaitAsync(TimeSpan.FromSeconds(10), TimeProvider.System, TestContext.Current.CancellationToken));
        Assert.DoesNotContain("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
        Assert.Equal(LinkPhase.Connected, session.StateOf(PhoneRig.Work.Id).Phase);
    });

    [Fact]
    public void A_write_that_fails_during_the_removal_is_said_and_the_key_stays() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        _rig.Secrets.Reading = static () => throw new IOException("the disk is full");

        var why = await _rig.App.Session.RemoveKey(PhoneRig.Studio);

        Assert.Equal("This phone couldn't save, so the key may still be on the computer. Free some space and try again.", why);
        Assert.Contains("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void A_host_edit_that_was_not_saved_stops_the_removal_on_a_full_disk_and_says_so() => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        _rig.Store.Full = true;
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        var form = _rig.On<ComputerFormViewModel>();
        form.Host = "10.0.0.12";
        await form.Submit.Run();
        await _rig.Tap();   // the list is still in edit mode, so this opens the form
        await _rig.On<ComputerFormViewModel>().Remove.Run();

        await _rig.On<RemoveComputerViewModel>().Remove.Run();

        Stays(_rig.On<RemoveComputerViewModel>(), "couldn't save");
        Assert.Contains("sindri-phone:studio", _rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
    });

    [Fact]
    public void A_full_disk_does_not_stop_the_removal_of_a_key_that_is_marked()
    {
        var rig = new PhoneRig(new SavedComputer(PhoneRig.Studio, HasKey: true) { KeyMayBeThere = true });
        rig.Run(async () =>
        {
            await rig.Known(PhoneRig.Studio);
            rig.Store.Full = true;   // the connect's own notes fail, so the book is ahead of the disk
            await rig.Tap();
            var home = await rig.Until<HomeViewModel>();
            await rig.Until(() => home.IsLive);
            await home.OpenComputers.Run();
            await rig.On<ComputersViewModel>().ToggleEdit.Run();
            await rig.Tap();
            await rig.On<ComputerFormViewModel>().Remove.Run();

            await rig.On<RemoveComputerViewModel>().Remove.Run();

            Assert.DoesNotContain("sindri-phone:studio", rig.Machine.AuthorizedKeys, StringComparison.Ordinal);
        });
    }

    private void Stays(RemoveComputerViewModel remove, string why)
    {
        Assert.Same(remove, _rig.App.Screen);
        Assert.Contains(why, remove.Problem, StringComparison.Ordinal);
        _ = Assert.Single(_rig.Store.Data.Computers);
    }

    private void Flow(Func<RemoveComputerViewModel, Task> flow) => _rig.Run(async () =>
    {
        await _rig.Known(PhoneRig.Studio);
        await _rig.On<ComputersViewModel>().ToggleEdit.Run();
        await _rig.Tap();
        await _rig.On<ComputerFormViewModel>().Remove.Run();
        await flow(_rig.On<RemoveComputerViewModel>());
    });
}
