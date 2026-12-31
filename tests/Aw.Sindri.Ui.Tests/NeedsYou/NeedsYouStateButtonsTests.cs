using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.NeedsYou;

/// <summary>Needs-you inbox state buttons, CopyAction link copy, and card-level CLI visibility (#3062).</summary>
[Lane(TestLane.Unit)]
public sealed class NeedsYouStateButtonsTests
{
    private static readonly Uri _pr = new("https://github.com/acme/web/pull/12");
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly FakeClipboard _clipboard = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(NeedsYouViewModel List, NeedsYouPageViewModel Page)> Page(NeedsYouFeed feed, FakeLauncher? launcher = null)
    {
        var list = new NeedsYouViewModel(new Preferences(new InMemoryPreferencesStore()), new FakeMotionPreference(), _clock);
        await list.Restore(Token);
        list.Update(feed);
        return (list, new NeedsYouPageViewModel(list, _clock, _clipboard, launcher ?? new FakeLauncher()));
    }

    [Fact]
    public async Task Decision_card_hides_CLI_when_bar_has_buttons_and_keeps_it_when_bar_has_none()
    {
        var withButtons = NeedsYouRows.Decision("decision:DEC-1");
        var withoutButtons = NeedsYouRows.Decision("decision:DEC-2") with { Actions = [] };
        var (_, page) = await Page(new NeedsYouFeed([withButtons, withoutButtons], string.Empty));

        page.Select(withButtons.Id);
        Assert.Equal((true, true, false), (page.Card!.ShowsCliUpFront, page.Bar.HasBar, page.ShowsCardCli));

        page.Select(withoutButtons.Id);
        Assert.Equal((true, false, true), (page.Card!.ShowsCliUpFront, page.Bar.HasBar, page.ShowsCardCli));
    }

    [Fact]
    public async Task Row_card_hides_CLI_only_when_ready_buttons_show_and_leaves_sheet_property_intact()
    {
        var ready = NeedsYouRows.Note();
        var pending = NeedsYouRows.Failure();
        var (_, page) = await Page(new NeedsYouFeed([ready, pending], string.Empty));

        page.Select(ready.Id);
        Assert.Equal((true, false), (page.Card!.ShowsCliUpFront, page.ShowsCardCli));

        page.Select(pending.Id);
        Assert.Equal((true, true), (page.Card!.ShowsCliUpFront, page.ShowsCardCli));
    }

    [Fact]
    public async Task Refused_pull_request_link_uses_CopyAction_and_resets_when_switching_cards()
    {
        var first = NeedsYouRows.Decision("decision:DEC-1");
        var second = NeedsYouRows.Decision("decision:DEC-2");
        var (_, page) = await Page(new NeedsYouFeed([first, second], string.Empty), new FakeLauncher { Refuse = true });
        page.Select(first.Id);

        await page.OpenPrLink(_pr);
        Assert.Equal((true, _pr.AbsoluteUri, Labels.CopyLink), (page.PrLaunch.HasFailedUrl, page.PrLaunch.FailedUrl, page.PrCopy.Label));

        await page.CopyPrLink(Token);
        Assert.Equal((_pr.AbsoluteUri, Labels.Copied, Labels.Copied, true), (_clipboard.Text, page.PrCopy.Label, page.PrCopy.Announcement, page.PrCopy.IsAnnouncing));

        page.Select(second.Id);
        Assert.Equal((false, false, string.Empty), (page.PrLaunch.Failed, page.PrLaunch.HasFailedUrl, page.PrLaunch.FailedUrl));

        await page.OpenPrLink(_pr);
        page.PrLaunch.Record(opened: false, "File missing");
        Assert.Equal((true, false, string.Empty), (page.PrLaunch.Failed, page.PrLaunch.HasFailedUrl, page.PrLaunch.FailedUrl));
    }

    [Fact]
    public async Task Stalled_banner_hides_Retry_while_rebuilding_and_uses_Rebuild_when_available()
    {
        var (list, page) = await Page(new NeedsYouFeed([NeedsYouRows.Decision()], "Rebuilding views…") { Rebuilding = true });
        Assert.Equal((true, false), (page.HasBanner, page.ShowBannerRetry));

        list.Update(new NeedsYouFeed([NeedsYouRows.Decision()], "Views are stalled.") { Stalled = true });
        var retried = 0;
        page.RetryRequested += (_, _) => retried++;

        Assert.Equal((true, false, true), (page.HasBanner, page.HasRebuild, page.ShowBannerRetry));
        page.Retry();
        Assert.Equal(1, retried);

        var row = new CommandRowView("RebuildViews", "desk", [], Terminal: false, Method: "POST", Route: "/sindri/views/rebuild", Cli: "sindri views rebuild", Ui: "ready", Destructive: false, ReadsViews: false, Shortcut: null);
        var rebuild = new ControlViewModel(row, send: null, _clipboard, _clock);
        page.SetRebuild(rebuild);

        Assert.Equal((true, false), (page.HasRebuild, page.ShowBannerRetry));
        Assert.Same(rebuild, page.BannerRebuild);
    }
}
