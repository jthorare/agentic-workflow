using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.Views.NeedsYou;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>Needs-you inbox stalled banner Rebuild/Retry, Copy link on PR launch failure, and hidden decision CLI in a window (#3062).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class NeedsYouStateButtonsViewTests : FrameHost
{
    private static readonly Uri _pr = new("https://github.com/acme/web/pull/12");

    private static void Click(Window window, string name) => Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task Stalled_banner_link_failure_and_decision_card_buttons_work_in_a_window() => OnUi(async () =>
    {
        var clock = new FakeTimeProvider(A.Noon);
        var clipboard = new FakeClipboard();
        var list = new NeedsYouViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), clock);
        await list.Restore(Token);
        list.Update(new NeedsYouFeed([NeedsYouRows.Decision()], "Views are stalled.") { Stalled = true });
        var page = new NeedsYouPageViewModel(list, clock, clipboard, new FakeLauncher { Refuse = true });
        page.SelectFirst();
        var retried = 0;
        page.RetryRequested += (_, _) => retried++;

        var window = new Window { Width = 1200, Height = 900, Content = new NeedsYouPage { DataContext = page } };
        window.Show();
        try
        {
            Settle(window);
            Assert.False(Visible(window, "NeedsYouCardCliBox"));
            Assert.True(Visible(window, "NeedsYouBannerRetry"));

            Click(window, "NeedsYouBannerRetry");
            Assert.Equal(1, retried);

            await page.OpenPrLink(_pr);
            Settle(window);
            Assert.True(Visible(window, "NeedsYouCardPrCopyLink"));

            Click(window, "NeedsYouCardPrCopyLink");
            await Until(window, () => string.Equals(clipboard.Text, _pr.AbsoluteUri, StringComparison.Ordinal) && string.Equals(page.PrCopy.Label, Labels.Copied, StringComparison.Ordinal));
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public Task Shell_wires_stalled_views_Rebuild_control_into_NeedsYouBannerRebuild() => OnUi(async () =>
    {
        Server.ServiceView = RouteAnswer.UiScenarios("services", "stalled");
        Server.QueueView = RouteAnswer.UiScenarios("queue", "stalled");
        Server.NeedsYouView = RouteAnswer.Api("needs-you", "stalled");
        var (window, shell) = await Connected(ready: s => s.Health.Banner.HasRebuild, width: 1200, height: 900);
        shell.OpenNeedsYouInbox();

        await Until(window, () => shell.Inbox.HasRebuild && Visible(window, "NeedsYouBannerRebuild"));
        Assert.False(Visible(window, "NeedsYouBannerRetry"));
    });
}
