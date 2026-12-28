using System.Net;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

[Trait("Lane", "unit")]
public sealed class NoticesFlowTests
{
    private const string Set = "PUT /app/push";
    private const string Clear = "DELETE /app/push";

    private readonly PhoneRig _rig = new(new SavedComputer(PhoneRig.Studio, HasKey: true));

    public NoticesFlowTests()
    {
        _rig.Sindri.On(Set, string.Empty, HttpStatusCode.NoContent);
        _rig.Sindri.On(Clear, string.Empty, HttpStatusCode.NoContent);
    }

    [Fact]
    public void It_is_off_at_first_and_a_connect_neither_asks_iOS_nor_calls_the_computer() => _rig.Run(async () =>
    {
        await Connect();

        Assert.Equal("Off", _rig.On<ComputersViewModel>().NoticesLine);
        Assert.Equal(0, _rig.Notices.Asked);
        Assert.Empty(Calls());
    });

    [Fact]
    public void Turning_it_on_asks_iOS_and_gives_the_connected_computer_the_address() => _rig.Run(async () =>
    {
        await Connect();
        var page = await Open();

        await page.Toggle.Run();

        Assert.Equal((1, true, true), (_rig.Notices.Asked, page.IsOn, _rig.Store.Data.Notices));
        Assert.Equal([Set], Calls());
        Assert.Contains($$"""{"token":"{{FakePhoneNotices.First}}","environment":"sandbox"}""", _rig.Sindri.Bodies);
        Assert.Equal(new NoticeRow("studio-mac", "On"), Assert.Single(page.Rows));
    });

    [Fact]
    public void A_computer_gets_it_at_the_next_connect_when_none_was_connected() => _rig.Run(async () =>
    {
        var page = await Open();
        await page.Toggle.Run();
        Assert.Empty(Calls());
        Assert.Equal("Turned on at the next connect", Assert.Single(page.Rows).Line);

        await page.Back.Run();
        await Connect();
        await Told(1);

        Assert.Equal([Set], Calls());
    });

    [Fact]
    public void Changed_token_is_sent_at_the_next_connect() => _rig.Run(async () =>
    {
        var page = await TurnOnWhileConnected();
        await page.Back.Run();
        _rig.Notices.Given = FakePhoneNotices.Second;

        await Disconnect();
        await Visit();
        await Told(2);

        Assert.Equal([Set, Set], Calls());
        Assert.Contains(FakePhoneNotices.Second, _rig.Sindri.Bodies[^1], StringComparison.Ordinal);
    });

    [Fact]
    public void Turning_it_off_takes_the_address_back() => _rig.Run(async () =>
    {
        var page = await TurnOnWhileConnected();

        await page.Toggle.Run();
        await _rig.App.Notices.Settled;

        Assert.Equal((false, false, false), (page.IsOn, _rig.Store.Data.Notices, _rig.Store.Data.Computers[0].HasAddress));
        Assert.Equal([Set, Clear], Calls());
        Assert.Equal("Off", Assert.Single(page.Rows).Line);
    });

    [Fact]
    public void Turned_off_while_away_it_is_taken_back_at_the_next_connect() => _rig.Run(async () =>
    {
        var page = await TurnOnWhileConnected();
        await Disconnect();
        await page.Toggle.Run();
        Assert.Equal("Turned off at the next connect", Assert.Single(page.Rows).Line);

        await page.Back.Run();
        await Visit();
        await Told(2);

        Assert.Equal([Set, Clear], Calls());
        Assert.False(_rig.Store.Data.Computers[0].HasAddress);
    });

    [Fact]
    public void Denied_by_iOS_shows_the_way_to_Settings() => _rig.Run(async () =>
    {
        _rig.Notices.Answer = NoticePermission.Denied;
        await Connect();
        var page = await Open();

        await page.Toggle.Run();

        Assert.Equal((false, true, false), (page.IsOn, page.IsRefused, _rig.Store.Data.Notices));
        Assert.Empty(Calls());
        await page.OpenSettings.Run();
        Assert.Equal(1, _rig.System.SettingsOpened);
    });

    [Fact]
    public void Allowed_in_Settings_the_refusal_is_gone_when_the_app_is_back() => _rig.Run(async () =>
    {
        _rig.Notices.Now = NoticePermission.Denied;
        var page = await Open();
        Assert.True(page.IsRefused);

        await _rig.App.Leave();
        _rig.Notices.Now = NoticePermission.Allowed;
        await _rig.App.Return();

        Assert.False(page.IsRefused);
    });

    [Fact]
    public void A_Sindri_without_the_route_says_to_update_it() => _rig.Run(async () =>
    {
        _rig.Sindri.On(Set, """{"title":"SND-AUTH-002"}""", HttpStatusCode.Forbidden);

        var page = await TurnOnWhileConnected();

        Assert.Equal("Its Sindri is too old for notifications. Update Sindri on it.", Assert.Single(page.Rows).Line);
        Assert.True(page.CanTryAgain);
        Assert.False(_rig.Store.Data.Computers[0].HasAddress);
    });

    [Fact]
    public void When_Apple_gives_no_address_the_page_says_so_and_Try_again_sends_it() => _rig.Run(async () =>
    {
        _rig.Notices.Given = null;
        var page = await TurnOnWhileConnected();
        Assert.Equal("Apple gave this phone no address. Check the network.", Assert.Single(page.Rows).Line);
        Assert.Empty(Calls());

        _rig.Notices.Given = FakePhoneNotices.First;
        await page.TryAgain.Run();

        Assert.Equal([Set], Calls());
        Assert.Equal(("On", false), (Assert.Single(page.Rows).Line, page.CanTryAgain));
    });

    [Fact]
    public void The_address_is_in_nothing_the_app_writes_or_shows() => _rig.Run(async () =>
    {
        var page = await TurnOnWhileConnected();

        var shown = string.Join('\n', page.Rows.Select(static r => r.ToString()));
        Assert.DoesNotContain(FakePhoneNotices.First, _rig.Everything() + shown, StringComparison.Ordinal);
        Assert.Equal("PushAddress", new PushAddress(FakePhoneNotices.First, "sandbox").ToString());
    });

    private IEnumerable<string> Calls() => _rig.Sindri.Calls.Where(static c => c is Set or Clear);

    private async Task<NoticesViewModel> Open()
    {
        await _rig.On<ComputersViewModel>().OpenNotices.Run();
        return _rig.On<NoticesViewModel>();
    }

    private async Task Connect()
    {
        await _rig.Known(PhoneRig.Studio);
        await Visit();
    }

    // Connects and goes back to the list; the link stays up.
    private async Task Visit()
    {
        await _rig.Tap();
        var home = await _rig.Until<HomeViewModel>();
        await _rig.Until(() => _rig.LinkPhaseOf(0) == LinkPhase.Connected && home.IsLive);
        await _rig.App.Notices.Settled;
        await home.OpenComputers.Run();
    }

    private Task Disconnect() => _rig.App.Session.Disconnect(PhoneRig.Studio.Id);

    // The computer is told when the link says it is connected, which can be after the screen shows it.
    private async Task Told(int calls)
    {
        await _rig.Until(() => Calls().Count() >= calls);
        await _rig.App.Notices.Settled;
    }

    private async Task<NoticesViewModel> TurnOnWhileConnected()
    {
        await Connect();
        var page = await Open();
        await page.Toggle.Run();
        return page;
    }
}
