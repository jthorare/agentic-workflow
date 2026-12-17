using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>A failed GitHub refresh cannot verify the Reviews list, even when the cache is empty (#5224).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewsRefreshTests : FrameHost
{
    private const string AllClear = "Nothing waiting on you and no open PRs of yours.";

    private static JsonNode ListFor(string scenario) => JsonNode.Parse(GoldenFiles.Api("reviews", scenario))!;   // why: the golden is a JSON document

    private static RouteAnswer EmptyCache()
    {
        var list = ListFor("empty");
        var failure = ListFor("github-failing");
        list["freshness"] = failure["freshness"]?.DeepClone();
        list["stale"] = failure["stale"]?.DeepClone();
        list["library"] = ListFor("library-unreadable")["library"]?.DeepClone();
        return new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
    }

    private async Task<(ShellWindow Window, ReviewsPageViewModel Page)> Show(RouteAnswer answer, int width)
    {
        Server.ReviewsAnswer = answer;
        var (window, shell) = await Connected(width: width, height: 900);
        shell.GoTo(PageId.Reviews);
        await Until(window, () => !shell.Reviews.IsLoading);
        return (window, shell.Reviews);
    }

    [Theory]
    [InlineData(1728, "empty")]
    [InlineData(1000, "some")]
    public Task An_empty_cache_is_unverified_until_Retry_succeeds(int width, string recovery) => OnUi(async () =>
    {
        var (window, page) = await Show(EmptyCache(), width);
        Frame(window, "reviews-unverified-" + width.ToString(CultureInfo.InvariantCulture), "ph7-");

        Assert.DoesNotContain(AllClear, page.EmptyLines ?? [], StringComparer.Ordinal);
        Assert.Contains(page.EmptyLines ?? [], line => line.Contains("verif", StringComparison.OrdinalIgnoreCase));
        Assert.True(Visible(window, "ReviewsEmpty"));
        Assert.True(Visible(window, "ReviewsLibrary"));
        Assert.True(page.LibraryWarns);
        Assert.DoesNotContain("GitHub", page.SubLine, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GitHub", page.StaleText, StringComparison.Ordinal);
        Assert.Contains("23:45", page.StaleText, StringComparison.Ordinal);
        Assert.False(Visible(window, "ReviewsRetry"));
        Assert.True(Visible(window, "ReviewsStaleRetry"));

        Server.ReviewsAnswer = RouteAnswer.Api("reviews", recovery);
        Named<Button>(window, "ReviewsStaleRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !page.IsLoading && page.StaleText is null);

        Assert.False(Visible(window, "ReviewsStaleRetry"));
        Assert.Empty(page.Error);
        if (recovery == "empty")
        {
            Assert.Empty(page.Groups);
            Assert.Contains(AllClear, page.EmptyLines ?? [], StringComparer.Ordinal);
        }
        else
        {
            Assert.NotEmpty(page.Groups);
            Assert.Null(page.EmptyLines);
        }
    });

    [Fact]
    public Task A_populated_cache_keeps_the_rows_and_marks_them_stale() => OnUi(async () =>
    {
        var (window, page) = await Show(RouteAnswer.Api("reviews", "github-failing"), 1000);

        Assert.NotEmpty(page.Groups);
        Assert.Null(page.EmptyLines);
        Assert.True(Visible(window, "ReviewsStaleRetry"));
        Assert.Contains("23:45", page.StaleText, StringComparison.Ordinal);
        Assert.Contains("stale", page.StaleText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GitHub", page.SubLine, StringComparison.OrdinalIgnoreCase);
    });

    [Fact]
    public Task A_failed_request_retires_the_previous_all_clear() => OnUi(async () =>
    {
        var (window, page) = await Show(RouteAnswer.Api("reviews", "empty"), 1000);
        Assert.Contains(AllClear, page.EmptyLines ?? [], StringComparer.Ordinal);
        Server.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.BadGateway, "SND-REVIEW-502", "github returned 502");

        await page.Retry(Token);
        Settle(window);

        Assert.True(Visible(window, "ReviewsRetry"));
        Assert.DoesNotContain(AllClear, page.EmptyLines ?? [], StringComparer.Ordinal);
    });
}
