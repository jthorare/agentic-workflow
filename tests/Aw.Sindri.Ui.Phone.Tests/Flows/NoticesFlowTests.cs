using System.Text;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class NoticesFlowTests
{
    private const string Tells = "Sends notifications to this phone";

    private readonly NoticesRig _rig = new();

    private PhoneRig Phone => _rig.Phone;

    [Fact]
    public void It_is_off_at_first_and_a_connect_neither_asks_iOS_nor_calls_the_computer() => Phone.Run(async () =>
    {
        await _rig.Connect();

        Assert.Equal("Off", Phone.On<ComputersViewModel>().NoticesLine);
        Assert.Equal(0, Phone.Notices.Asked);
        Assert.Empty(_rig.Calls());
    });

    [Fact]
    public void Turning_a_computer_on_asks_iOS_and_gives_it_the_address() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();

        Assert.Equal((1, true), (Phone.Notices.Asked, _rig.Saved.WantsNotices));
        Assert.Equal([NoticesRig.Set], _rig.Calls(), StringComparer.Ordinal);
        Assert.Contains($$$"""{"token":"{{{FakePhoneNotices.First}}}","environment":"sandbox","categories":{"needsYou":true,"prReady":true,"mateUpdate":true}}""", Phone.Sindri.Bodies, StringComparer.Ordinal);
        Assert.Equal((true, Tells), (Assert.Single(page.Rows).IsOn, page.Rows[0].Line));
    });

    [Fact]
    public void With_no_computer_connected_the_row_still_moves_and_the_next_connect_sends() => Phone.Run(async () =>
    {
        var page = await _rig.Open();

        await _rig.Flip(page);

        Assert.Equal((true, "Turned on at the next connect"), (Assert.Single(page.Rows).IsOn, page.Rows[0].Line));
        await page.Back.Run();
        await _rig.Connect();
        await _rig.Told(1);
        Assert.Equal([NoticesRig.Set], _rig.Calls(), StringComparer.Ordinal);
    });

    [Fact]
    public void Changed_token_is_sent_at_the_next_connect() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        Phone.Notices.Given = FakePhoneNotices.Second;

        await _rig.Disconnect();
        await _rig.Visit();
        await _rig.Told(2);

        Assert.Contains(FakePhoneNotices.Second, Phone.Sindri.Bodies[^1], StringComparison.Ordinal);
    });

    [Fact]
    public void Turning_it_off_takes_the_address_back() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();

        await _rig.Flip(page);

        Assert.Equal((false, false, false), (_rig.Saved.WantsNotices, _rig.Saved.MayHoldAddress, _rig.Saved.AddressConfirmed));
        Assert.Equal([NoticesRig.Set, NoticesRig.Clear], _rig.Calls(), StringComparer.Ordinal);
        Assert.Equal("Off", Assert.Single(page.Rows).Line);
    });

    [Fact]
    public void Turned_off_while_away_it_is_taken_back_at_the_next_connect() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await _rig.Disconnect();
        await _rig.Flip(page);
        Assert.Equal("Turned off at the next connect", Assert.Single(page.Rows).Line);

        await page.Back.Run();
        await _rig.Visit();
        await _rig.Told(2);

        Assert.Equal([NoticesRig.Set, NoticesRig.Clear], _rig.Calls(), StringComparer.Ordinal);
        Assert.False(_rig.Saved.MayHoldAddress);
    });

    [Fact]
    public void Turned_off_while_the_address_is_on_its_way_it_is_taken_back_after_it() => Phone.Run(async () =>
    {
        await _rig.Connect();
        var page = await _rig.Open();
        var held = Phone.Sindri.Hold(NoticesRig.Set);
        await Assert.Single(page.Rows).Toggle.Run();
        await Phone.Until(() => _rig.Calls().Any());

        await Assert.Single(page.Rows).Toggle.Run();
        held.SetResult();
        await _rig.Told(2);

        Assert.Equal([NoticesRig.Set, NoticesRig.Clear], _rig.Calls(), StringComparer.Ordinal);
        Assert.False(_rig.Saved.MayHoldAddress);
    });

    [Fact]
    public void Denied_by_iOS_shows_only_the_way_to_Settings_and_turns_on_after_the_person_allows_it() => Phone.Run(async () =>
    {
        Phone.Notices.Answer = NoticeConsent.Denied;
        await _rig.Connect();
        var page = await _rig.Open();

        await _rig.Flip(page);

        Assert.True(page.IsRefused);
        Assert.False(page.HasRows);
        Assert.Empty(_rig.Calls());
        await page.OpenSettings.Run();
        Assert.Equal(1, Phone.System.SettingsOpened);

        await Phone.App.Leave();
        Phone.Notices.Now = NoticeConsent.Allowed;
        await Phone.App.Return();
        await _rig.Told(1);

        Assert.False(page.IsRefused);
        Assert.True(Assert.Single(page.Rows).IsOn);
    });

    [Fact]
    public void Permission_taken_away_while_on_sends_nothing_and_no_screen_says_On() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        Phone.Notices.Now = NoticeConsent.Denied;

        await _rig.Disconnect();
        await _rig.Visit();

        Assert.Equal([NoticesRig.Set], _rig.Calls(), StringComparer.Ordinal);
        Assert.Equal("Blocked", Phone.On<ComputersViewModel>().NoticesLine);
        page = await _rig.Open();
        Assert.True(page.IsRefused);
        Assert.False(page.HasRows);
    });

    [Fact]
    public void An_address_that_did_not_arrive_does_not_read_On_after_a_restart() => Phone.Run(async () =>
    {
        Phone.Sindri.Drop(NoticesRig.Set);

        var page = await _rig.TurnOnWhileConnected();

        Assert.Equal((true, false), (_rig.Saved.MayHoldAddress, _rig.Saved.AddressConfirmed));
        var restarted = PhoneStorage.ReadPhone(PhoneStorage.Write(Phone.Store.Data)).Data!.Computers[0];
        Assert.Equal("Turned on at the next connect", PhoneLabels.NoticeLine(restarted, fault: null));
        Assert.True(page.CanTryAgain);
    });

    [Fact]
    public void A_Sindri_without_the_route_says_to_update_it() => Phone.Run(async () =>
    {
        Phone.Sindri.On(NoticesRig.Set, """{"title":"SND-AUTH-002"}""", System.Net.HttpStatusCode.Forbidden);

        var page = await _rig.TurnOnWhileConnected();

        Assert.Equal("Its Sindri is too old for notifications. Update Sindri on it.", Assert.Single(page.Rows).Line);
        Assert.False(_rig.Saved.MayHoldAddress);
    });

    [Fact]
    public void Another_refusal_of_the_take_back_is_not_read_as_too_old_and_Try_again_works() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        Phone.Sindri.On(NoticesRig.Clear, """{"title":"SND-REMOTE-003"}""", System.Net.HttpStatusCode.Forbidden);

        await _rig.Flip(page);

        Assert.Equal("It didn't answer. Turned off at the next connect.", Assert.Single(page.Rows).Line);
        Phone.Sindri.On(NoticesRig.Clear, string.Empty, System.Net.HttpStatusCode.NoContent);
        await page.TryAgain.Run();
        Assert.Equal(("Off", false), (Assert.Single(page.Rows).Line, page.CanTryAgain));
    });

    [Fact]
    public void When_Apple_gives_no_address_the_page_says_so_and_Try_again_sends_it() => Phone.Run(async () =>
    {
        Phone.Notices.Given = null;
        var page = await _rig.TurnOnWhileConnected();
        Assert.Equal("Apple gave this phone no address for notifications.", Assert.Single(page.Rows).Line);
        Assert.Empty(_rig.Calls());

        Phone.Notices.Given = FakePhoneNotices.First;
        await page.TryAgain.Run();

        Assert.Equal([NoticesRig.Set], _rig.Calls(), StringComparer.Ordinal);
        Assert.Equal((Tells, false), (Assert.Single(page.Rows).Line, page.CanTryAgain));
    });

    [Fact]
    public void An_address_that_Apple_gives_late_is_still_sent() => Phone.Run(async () =>
    {
        await _rig.Connect();
        var page = await _rig.Open();
        var late = Phone.Notices.Late = new TaskCompletionSource<PushAddress?>();
        await Assert.Single(page.Rows).Toggle.Run();
        await Phone.Until(() => _rig.Saved.WantsNotices && page.CanTryAgain, clock: true);

        Phone.Notices.Late = null;
        late.SetResult(new PushAddress(FakePhoneNotices.First, "sandbox"));
        await _rig.Told(1);

        Assert.Equal([NoticesRig.Set], _rig.Calls(), StringComparer.Ordinal);
    });

    [Fact]
    public void Removing_a_connected_computer_takes_the_address_back_first() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();

        var remove = await RemovePage();
        Assert.Null(remove.AddressNote);
        await remove.Remove.Run();

        Assert.Equal([NoticesRig.Set, NoticesRig.Clear], _rig.Calls(), StringComparer.Ordinal);
        Assert.Empty(Phone.Store.Data.Computers);
    });

    [Fact]
    public void Removing_a_computer_that_is_away_says_that_it_may_still_hold_the_address() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        await _rig.Disconnect();

        var remove = await RemovePage();

        Assert.Contains("may still hold", remove.AddressNote, StringComparison.Ordinal);
    });

    [Fact]
    public void Removing_does_not_wait_long_behind_a_call_that_hangs() => Phone.Run(async () =>
    {
        await _rig.Connect();
        var page = await _rig.Open();
        var held = Phone.Sindri.Hold(NoticesRig.Set);
        await Assert.Single(page.Rows).Toggle.Run();
        await Phone.Until(() => _rig.Calls().Any());
        await page.Back.Run();

        var removing = (await RemovePage()).RemoveHereOnly.Run();
        Phone.Clock.Advance(TimeSpan.FromSeconds(5));
        await removing;

        Assert.Empty(Phone.Store.Data.Computers);
        held.SetResult();
    });

    [Fact]
    public void Cancel_while_the_computer_is_told_to_forget_keeps_the_key_the_computer_and_the_switch() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        var remove = await RemovePage();
        var held = Phone.Sindri.Hold(NoticesRig.Clear);

        var run = remove.Remove.Run();
        await Phone.Until(() => _rig.Calls().Contains(NoticesRig.Clear, StringComparer.Ordinal));
        await remove.Cancel.Run();
        held.SetResult();
        await run;

        Assert.Contains("sindri-phone:studio", Phone.Machine.AuthorizedKeys, StringComparison.Ordinal);
        Assert.True(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
    });

    [Fact]
    public void A_computer_that_does_not_forget_stays_and_can_still_leave_from_this_phone_only() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();
        await page.Back.Run();
        Phone.Sindri.On(NoticesRig.Clear, """{"title":"SND-REMOTE-003"}""", System.Net.HttpStatusCode.Forbidden);
        var remove = await RemovePage();

        await remove.Remove.Run();

        Assert.Contains("notifications off", remove.Problem, StringComparison.Ordinal);
        Assert.Contains("sindri remote revoke", remove.Problem, StringComparison.Ordinal);
        Assert.False(Assert.Single(Phone.Store.Data.Computers).WantsNotices);
        await remove.RemoveHereOnly.Run();
        Assert.Empty(Phone.Store.Data.Computers);
    });

    [Fact]
    public void The_address_is_in_nothing_the_app_saves_or_shows() => Phone.Run(async () =>
    {
        var page = await _rig.TurnOnWhileConnected();

        var saved = Encoding.UTF8.GetString(PhoneStorage.Write(Phone.Store.Data));
        var shown = string.Join('\n', page.Rows.Select(static r => r.Name + r.Line));
        Assert.DoesNotContain(FakePhoneNotices.First, saved + Phone.Everything() + shown, StringComparison.Ordinal);
        Assert.Equal("PushAddress", new PushAddress(FakePhoneNotices.First, "sandbox").ToString());
    });

    // From the list: Edit, the computer's row, Remove.
    private async Task<RemoveComputerViewModel> RemovePage()
    {
        await Phone.On<ComputersViewModel>().ToggleEdit.Run();
        await Phone.Tap();
        await Phone.On<ComputerFormViewModel>().Remove.Run();
        return Phone.On<RemoveComputerViewModel>();
    }
}
