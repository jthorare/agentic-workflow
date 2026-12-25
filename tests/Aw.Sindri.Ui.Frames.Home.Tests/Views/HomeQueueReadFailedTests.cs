using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Queue;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Home.Tests.Views;

/// <summary>#3056: a failed queue read on Home says so with Retry instead of showing empty, and stalled or stale cards offer Retry beside them.</summary>
[Lane(TestLane.Integration)]
public sealed class HomeQueueReadFailedTests : FrameHost
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");

    [Theory]
    [InlineData(1280)]
    [InlineData(1000)]
    public Task A_failed_queue_read_shows_a_failed_line_and_retry_not_empty_text(double width) => OnUi(async () =>
    {
        Server.QueueView = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-TEST-500", "boom");

        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Home);
        Settle(window);

        var home = VisibleHome(window);
        Assert.True(Visible(home, "RunningFailed"));
        Assert.True(Visible(home, "RunningRetry"));
        Assert.True(Visible(home, "QueuedFailed"));
        Assert.True(Visible(home, "QueuedRetry"));
        Assert.False(Visible(home, "RunningEmpty"));
        Assert.False(Visible(home, "QueuedEmpty"));
        Assert.DoesNotContain(
            Named<Control>(home, "PanelGrid").GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text is { } text && text.Contains("SND-TEST-500", StringComparison.Ordinal));
    });

    [Fact]
    public Task Retry_after_a_failed_queue_read_loads_the_rows() => OnUi(async () =>
    {
        Server.QueueView = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-TEST-500", "boom");

        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Home);
        Settle(window);

        var home = VisibleHome(window);
        var retry = home.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && string.Equals(b.Name, "RunningRetry", StringComparison.Ordinal));
        Assert.NotNull(retry);

        Server.QueueView = RouteAnswer.SpecShaped("queue", "fixture");
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !shell.Queue.HasProblem && shell.Queue.QueuedRows.Count > 0, "the queue never loaded after Retry");

        Assert.False(Visible(home, "RunningFailed"));
        Assert.False(Visible(home, "QueuedFailed"));
        Assert.Contains(home.GetVisualDescendants().OfType<CompactItemRow>(), r => r.IsEffectivelyVisible);
    });

    [Fact]
    public Task Stalled_needs_you_rows_show_retry_beside_the_banner_and_retry_reloads() => OnUi(async () =>
    {
        Server.NeedsYouView = RouteAnswer.Api("needs-you", "stalled");

        var (window, shell) = await Connected(ready: s => s.NeedsYou.HasBanner, width: 1280, height: 900);
        shell.GoTo(PageId.Home);
        Settle(window);

        var home = VisibleHome(window);
        Assert.True(Visible(home, "NeedsYouBanner"));
        Assert.True(Visible(home, "NeedsYouStaleRetry"));

        Server.NeedsYouView = RouteAnswer.Api("needs-you", "fixture");
        Named<Button>(home, "NeedsYouStaleRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !shell.NeedsYou.HasBanner, "the stalled Needs you banner never cleared after Retry");

        Assert.False(Visible(home, "NeedsYouStaleRetry"));
    });

    [Fact]
    public Task Rebuilding_needs_you_rows_hide_the_stalled_retry_button() => OnUi(async () =>
    {
        Server.NeedsYouView = RouteAnswer.Api("needs-you", "rebuilding");

        var (window, shell) = await Connected(ready: s => s.NeedsYou.HasBanner, width: 1280, height: 900);
        shell.GoTo(PageId.Home);
        Settle(window);

        var home = VisibleHome(window);
        Assert.True(Visible(home, "NeedsYouBanner"));
        Assert.False(Visible(home, "NeedsYouStaleRetry"));
    });

    [Fact]
    public Task Stale_queue_panels_show_retry_beside_their_stale_marks_and_retry_clears_them() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Home);
        Settle(window);

        Server.QueueView = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "behind");
        await shell.Queue.Refresh(_api, Token);
        Settle(window);

        var home = VisibleHome(window);
        Assert.True(Visible(home, "RunningStale"));
        Assert.True(Visible(home, "RunningStaleRetry"));
        Assert.True(Visible(home, "QueuedStale"));
        Assert.True(Visible(home, "QueuedStaleRetry"));

        Server.QueueView = RouteAnswer.SpecShaped("queue", "fixture");
        Named<Button>(home, "QueuedStaleRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !shell.Queue.IsStale, "the stale queue panels never cleared after Retry");

        Assert.False(Visible(home, "RunningStale"));
        Assert.False(Visible(home, "QueuedStale"));
    });

    [Fact]
    public Task Stale_health_strip_shows_retry_and_clicking_it_refreshes_health() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Home);
        Settle(window);

        Server.FailPing = true;
        Clock.Advance(ShellViewModel.StaleAfter);
        await Until(window, () => shell.State == ShellState.Stale, "the shell never became stale");

        var home = VisibleHome(window);
        Assert.True(Visible(home, "StripStale"));
        Assert.True(Visible(home, "StripStaleRetry"));

        Named<Button>(home, "StripStaleRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.State == ShellState.Normal, "the health strip never recovered after Retry");

        Assert.False(Visible(home, "StripStale"));
        Assert.False(Visible(home, "StripStaleRetry"));
    });

    private static HomePage VisibleHome(Window window) =>
        window.GetVisualDescendants().OfType<HomePage>().Single(h => h.IsEffectivelyVisible);
}
