using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>A Reviews list that could not be read has Retry and no raw code in its line (#3065).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsRetryTests
{
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_failed_read_says_so_without_the_code_and_offers_Try_again()
    {
        _f.Server.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.BadGateway, "SND-REVIEW-502", "github returned 502");

        var page = await _f.Shown(Token);

        Assert.Equal(("Retry", "Couldn't read your PRs just now. Github returned 502"), (page.RetryText, page.Error));
        Assert.DoesNotContain("SND-REVIEW-502", page.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Try_again_reads_the_list_and_clears_the_line()
    {
        _f.Server.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.BadGateway, "SND-REVIEW-502", "github returned 502");
        var page = await _f.Shown(Token);
        _f.Serve("some");

        await page.Retry(Token);

        Assert.Equal(string.Empty, page.Error);
    }

    [Fact]
    public async Task A_failed_retry_keeps_cached_rows_with_one_error_and_one_retry()
    {
        _f.Serve("github-failing");
        var page = await _f.Shown(Token);
        _f.Server.ReviewsAnswer = RouteAnswer.Problem(HttpStatusCode.BadGateway, "SND-REVIEW-502", "github returned 502");

        await page.Retry(Token);

        Assert.NotEmpty(page.Groups);
        Assert.Contains("stale", page.SubLine, StringComparison.Ordinal);
        Assert.NotEmpty(page.Error);
        Assert.Null(page.StaleText);
        Assert.Null(page.EmptyLines);
    }

    [Fact]
    public async Task A_list_that_read_has_no_Try_again()
    {
        _f.Serve("some");

        var page = await _f.Shown(Token);

        Assert.Equal(string.Empty, page.Error);
    }
}
