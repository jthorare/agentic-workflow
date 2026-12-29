using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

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

    private sealed class Page : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public int GaveUp { get; private set; }

        public void LinkGaveUp() => GaveUp++;
    }
}
