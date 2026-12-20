using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>The Library button stays separate from the one GitHub warning at both screenshot widths (#5224).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewsRefreshLayoutTests : FrameHost
{
    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task The_Library_error_and_GitHub_retry_fit_without_overlap(int width) => OnUi(async () =>
    {
        Server.ReviewsAnswer = ReviewsRefreshFixture.EmptyCache();
        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading);

        Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
        var frame = "reviews-layout-" + width.ToString(CultureInfo.InvariantCulture);
        TestContext.Current.TestOutputHelper?.WriteLine($"{frame} on {RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}, theme {window.ActualThemeVariant}");
        Frame(window, frame, "ph7-");

        var root = Named<StackPanel>(window, "ReviewsRoot");
        var texts = root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        var warning = Assert.Single(texts, t => t.Text?.Contains("GitHub", StringComparison.Ordinal) == true);
        Assert.Equal("PR list is from 23:45. GitHub didn't answer.", warning.Text);
        var library = Named<Button>(root, "ReviewsLibrary");
        var label = Assert.Single(texts, t => t.Text?.Contains("Library", StringComparison.Ordinal) == true);
        Assert.Equal("Library: 33 docs, 1 folder can't be read", label.Text);
        Assert.True(library.IsVisualAncestorOf(label));
        var retry = Assert.Single(root.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content is string s && s == "Retry");
        Assert.True(Named<Grid>(root, "ReviewsStale").IsVisualAncestorOf(retry));

        var action = Within(window, retry);
        var message = Within(window, warning);
        var header = Within(window, library);
        Assert.True(message.Right <= action.Left);
        Assert.True(header.Bottom <= Math.Min(message.Top, action.Top));
        Assert.True(Within(window, Named<TextBlock>(root, "ReviewsSubLine")).Right <= header.Left);
        Assert.True(Within(window, Named<Border>(root, "ReviewsEmpty")).Top >= Math.Max(action.Bottom, message.Bottom));
        AssertFits(warning);
        AssertFits(label);
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public Task Freshness_and_stale_share_one_warning_until_a_failed_Retry_replaces_it(bool populated, bool neverRead) => OnUi(async () =>
    {
        var list = ReviewsRefreshFixture.Golden("github-failing");
        var warning = neverRead ? "PR list was never read. GitHub didn't answer." : "PR list is from 23:45. GitHub didn't answer.";
        Assert.IsType<JsonObject>(list["stale"])["text"] = warning;
        if (neverRead)
        {
            var freshness = Assert.IsType<JsonArray>(list["freshness"]);
            Assert.IsType<JsonObject>(freshness[0])["at"] = null;
        }

        if (!populated)
        {
            var empty = ReviewsRefreshFixture.Golden("empty");
            list["groups"] = empty["groups"]?.DeepClone();
            list["empty"] = empty["empty"]?.DeepClone();
            list["waitingCount"] = 0;
        }

        Server.ReviewsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        var (window, shell) = await Connected(width: 1000, height: 900);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading);

        var root = Named<StackPanel>(window, "ReviewsRoot");
        var retry = AssertSingleWarning(root, populated, transportFailed: false);
        Assert.Equal(populated ? "reviews as joi-example · 4 open PRs in 2 repos" : "reviews as joi-example", Named<TextBlock>(root, "ReviewsSubLine").Text);
        Assert.Contains(VisibleText(root), text => text == (populated ? warning + " These PRs may be stale." : warning));

        Server.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.BadGateway, "SND-REVIEW-502", "github returned 502");
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !shell.Reviews.IsLoading && Visible(root, "ReviewsErrorRow"));

        _ = AssertSingleWarning(root, populated, transportFailed: true);
        Assert.Equal(populated ? "These PRs may be stale." : string.Empty, Named<TextBlock>(root, "ReviewsSubLine").Text);
        Assert.Equal("Couldn't read your PRs just now. Github returned 502", Named<TextBlock>(root, "ReviewsError").Text);
        await AssertOwnPullsStay(window, shell.Reviews, root, populated);
    });

    // An unanswered GitHub read drops no PR: the reader's own is still on the My PRs board (#5584).
    private static async Task AssertOwnPullsStay(Window window, ReviewsPageViewModel reviews, Control root, bool populated)
    {
        await reviews.SelectBoard(ReviewBoard.MyPrs);
        await Until(window, () => VisibleText(root).Contains("Cache the repo list between syncs", StringComparer.Ordinal) == populated);
    }

    private static IEnumerable<string> VisibleText(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty);

    private static Button AssertSingleWarning(Control root, bool populated, bool transportFailed)
    {
        var texts = VisibleText(root).ToList();
        Assert.DoesNotContain(texts, text => text.Contains("not answering", StringComparison.OrdinalIgnoreCase));
        _ = Assert.Single(texts, text => text.Contains("GitHub", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(transportFailed, Visible(root, "ReviewsErrorRow"));
        Assert.Equal(!transportFailed, Visible(root, "ReviewsStale"));
        Assert.Equal(!populated, Visible(root, "ReviewsEmpty"));
        if (populated)
        {
            Assert.Contains("Add retry budget to the sync worker", texts, StringComparer.Ordinal);
            Assert.DoesNotContain("Cache the repo list between syncs", texts, StringComparer.Ordinal);   // the reader's own PR: on the My PRs board (#5584)
        }
        else
        {
            Assert.Contains("We couldn't verify the current PR list.", texts, StringComparer.Ordinal);
        }

        var retry = Assert.Single(root.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content is string s && s == "Retry");
        Assert.Equal(transportFailed ? "ReviewsRetry" : "ReviewsStaleRetry", retry.Name);
        return retry;
    }

    private static Rect Within(Window window, Control control)
    {
        Assert.True(control.IsEffectivelyVisible);
        var bounds = new Rect(Assert.NotNull(control.TranslatePoint(default, window)), control.Bounds.Size);
        Assert.True(bounds.Width > 0 && bounds.Height > 0);
        Assert.True(new Rect(window.ClientSize).Contains(bounds));
        return bounds;
    }

    private static void AssertFits(TextBlock text)
    {
        Assert.DoesNotContain(text.TextLayout.TextLines, line => line.HasCollapsed);
        Assert.True(text.TextLayout.Width <= text.Bounds.Width + 1);
        Assert.True(text.TextLayout.Height <= text.Bounds.Height + 1);
    }
}
