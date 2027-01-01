using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>What stays as it was: a row through its changes, and the switch of a computer that was not removed after all.</summary>
[Trait("Lane", "unit")]
public sealed class NoticesKeptTests
{
    private readonly NoticesRig _rig = new();

    private PhoneRig Phone => _rig.Phone;

    [Fact]
    public void A_computers_row_is_the_same_one_after_a_tap_an_answer_and_a_new_connection() => Phone.Run(async () =>
    {
        await _rig.Connect();
        var page = await _rig.Open();
        var row = Assert.Single(page.Rows);

        await _rig.Flip(page);
        Assert.Same(row, Assert.Single(page.Rows));
        Assert.Equal((true, "Sends notifications to this phone"), (row.IsOn, row.Line));

        await _rig.Disconnect();
        await Phone.App.Session.Connect();
        await _rig.Told(2);

        Assert.Same(row, Assert.Single(page.Rows));
    });

    [Fact]
    public void A_key_that_could_not_be_removed_keeps_the_computer_and_its_switch() => Phone.Run(async () =>
    {
        var remove = await RemovePageWhileOn();
        Phone.Transport.ThrowOnOpen = new OperationCanceledException("no answer in 15 seconds");

        await remove.Remove.Run();

        Assert.NotNull(remove.Problem);
        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    [Fact]
    public void An_app_lock_while_the_computer_is_told_to_forget_keeps_the_key_the_computer_and_the_switch()
    {
        Phone.Store.Data = Phone.Store.Data with { LockAfter = TimeSpan.Zero };
        Phone.Run(async () =>
        {
            var remove = await RemovePageWhileOn();
            var held = Phone.Sindri.Hold(NoticesRig.Clear);
            var run = remove.Remove.Run();
            await Phone.Until(() => _rig.Calls().Contains(NoticesRig.Clear, StringComparer.Ordinal));

            await Phone.App.Leave();
            await Phone.App.Return();
            held.SetResult();
            await run;

            Assert.Contains("sindri-phone:studio", Phone.Machine.AuthorizedKeys, StringComparison.Ordinal);
            Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
        });
    }

    [Fact]
    public void From_this_phone_only_that_is_cancelled_keeps_the_switch() => Phone.Run(async () =>
    {
        var remove = await RemovePageThatWasRefused();
        var held = Phone.Sindri.Hold(NoticesRig.Clear);

        var run = remove.RemoveHereOnly.Run();
        await Phone.Until(() => _rig.Calls().Where(static c => string.Equals(c, NoticesRig.Clear, StringComparison.Ordinal)).Take(3).Count() == 2);
        await remove.Cancel.Run();
        held.SetResult();
        await run;

        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    [Fact]
    public void From_this_phone_only_that_the_keychain_refuses_keeps_the_switch() => Phone.Run(async () =>
    {
        var remove = await RemovePageThatWasRefused();
        Phone.Secrets.Refuses = true;

        await remove.RemoveHereOnly.Run();

        Assert.NotNull(remove.Problem);
        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    [Fact]
    public void A_switch_the_person_turned_off_stays_off_when_a_cancelled_removal_ends() => Phone.Run(async () =>
    {
        var remove = await RemovePageWhileOn();
        var held = Phone.Sindri.Hold(NoticesRig.Clear);
        var run = remove.Remove.Run();
        await Phone.Until(() => _rig.Calls().Contains(NoticesRig.Clear, StringComparer.Ordinal));
        await remove.Cancel.Run();

        // The computer still hangs, so a tap is not waited for.
        var row = Assert.Single((await _rig.Open()).Rows);
        await row.Toggle.Run();
        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
        await row.Toggle.Run();
        held.SetResult();
        await run;
        await Phone.App.Notices.Settled;

        Assert.False(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    [Fact]
    public void A_second_removal_takes_over_what_the_first_turned_off() => Phone.Run(async () =>
    {
        var first = await RemovePageWhileOn();
        var held = Phone.Sindri.Hold(NoticesRig.Clear);
        var run = first.Remove.Run();
        await Phone.Until(() => _rig.Calls().Contains(NoticesRig.Clear, StringComparer.Ordinal));
        await first.Cancel.Run();

        // The list is still in Edit, so a tap opens the computer's form.
        await Phone.Tap();
        await Phone.On<ComputerFormViewModel>().Remove.Run();
        var second = Phone.On<RemoveComputerViewModel>();
        Phone.Transport.ThrowOnOpen = new OperationCanceledException("no answer in 15 seconds");
        var again = second.Remove.Run();
        Phone.Clock.Advance(TimeSpan.FromSeconds(5));
        await again;

        // The second one failed while the first still hangs: it puts the switch back itself.
        Assert.NotNull(second.Problem);
        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
        held.SetResult();
        await run;
        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    [Fact]
    public void Cancel_after_a_computer_refused_to_forget_puts_the_switch_back() => Phone.Run(async () =>
    {
        var remove = await RemovePageThatWasRefused();

        await remove.Cancel.Run();

        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    // Switch on while connected, then from the list: Edit, the computer's row, Remove.
    private async Task<RemoveComputerViewModel> RemovePageWhileOn()
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        await Phone.On<ComputersViewModel>().ToggleEdit.Run();
        await Phone.Tap();
        await Phone.On<ComputerFormViewModel>().Remove.Run();
        return Phone.On<RemoveComputerViewModel>();
    }

    // The computer refuses to forget the address, which is when the page offers "from this phone only".
    private async Task<RemoveComputerViewModel> RemovePageThatWasRefused()
    {
        var remove = await RemovePageWhileOn();
        Phone.Sindri.On(NoticesRig.Clear, """{"title":"SND-REMOTE-003"}""", System.Net.HttpStatusCode.Forbidden);
        await remove.Remove.Run();
        return remove;
    }
}
