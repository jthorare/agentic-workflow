using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>A link that is no longer being made again reaches the tabs.</summary>
[Trait("Lane", "unit")]
public sealed class LinkGaveUpFlowTests
{
    [Fact]
    public void A_link_that_failed_tells_each_tab_that_no_read_is_coming()
    {
        var page = new Page();
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            _ => [new PhonePage("Probe", page, static () => new object())]);
        home.Follow(LinkState.Connected(7415));
        Assert.Equal(0, page.GaveUp);

        home.Follow(LinkState.Failed(LinkFailure.ConnectionLost));

        Assert.Equal(1, page.GaveUp);
    }

    [Fact]
    public void The_page_over_the_tabs_is_told_too_also_one_that_opens_afterwards()
    {
        var (under, over, later) = (new Page(), new Page(), new Page());
        Action<PhonePage>? open = null;
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            show =>
            {
                open = show;
                return [new PhonePage("Probe", under, static () => new object())];
            });
        home.Follow(LinkState.Connected(7415));
        open!(new PhonePage("Over", over, static () => new object()));

        home.Follow(LinkState.Failed(LinkFailure.ConnectionLost));
        Assert.Equal(1, over.GaveUp);

        open(new PhonePage("Later", later, static () => new object()));
        Assert.Equal(1, later.GaveUp);
    }

    [Fact]
    public void A_link_that_stays_away_for_twenty_seconds_tells_each_tab_until_it_is_back() => UiPump.Run(async () =>
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var page = new Page();
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            _ => [new PhonePage("Probe", page, static () => new object())],
            banner: new AwayBanner(clock: clock));
        home.Follow(LinkState.Reconnecting(1));
        Assert.Equal(0, page.GaveUp);

        clock.Advance(TimeSpan.FromSeconds(20));
        await Task.Yield();
        await Task.Yield();

        Assert.True(page.GaveUp >= 1, "the tab hears that no read is coming");

        home.Follow(LinkState.Connected(7415));
        var told = page.GaveUp;
        clock.Advance(TimeSpan.FromSeconds(60));
        await Task.Yield();
        await Task.Yield();

        Assert.Equal(told, page.GaveUp);
        home.Drop();
    });

    private sealed class Page : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public int GaveUp { get; private set; }

        public void LinkGaveUp() => GaveUp++;
    }
}
