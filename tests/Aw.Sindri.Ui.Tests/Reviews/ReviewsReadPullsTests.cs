using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Reviews;

/// <summary>Reviews with GitHub connected and no repo read: it says so and offers the boards' repos, in place of "We couldn't verify the current PR list."</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewsReadPullsTests
{
    private const string Reason = "GitHub is connected, but Sindri doesn't read any repo's pull requests yet.";
    private const string Reading = "Reading pull requests of acme/app. The first read can take a few minutes.";
    private readonly ReviewsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonNode List(bool unread)
    {
        var list = ReviewsFixture.Golden("empty");
        list["freshness"] = new JsonArray();
        if (unread)
        {
            list["unread"] = new JsonArray("acme/app", "acme/web");
        }

        return list;
    }

    [Fact]
    public async Task The_page_says_why_and_offers_each_repo()
    {
        _f.Serve(List(unread: true));
        var page = await _f.Shown(Token);

        Assert.Equal([Reason], page.EmptyLines, StringComparer.Ordinal);
        Assert.Equal(["Read pull requests of acme/app", "Read pull requests of acme/web"], page.Offers.Select(static o => o.Text), StringComparer.Ordinal);
    }

    [Fact]
    public async Task One_press_reads_the_repo_until_GitHub_answers()
    {
        _f.Serve(List(unread: true));
        var page = await _f.Shown(Token);
        _f.Serve(List(unread: false));

        await page.PressRead(page.Offers[0], Token);
        var (sent, lines, offers) = (_f.Server.ReadPullsRepos, page.EmptyLines, page.Offers.Count);
        _f.Serve("empty");
        await page.Refresh(ReviewsFixture.Url, Token);

        Assert.Equal(["acme/app"], sent, StringComparer.Ordinal);
        Assert.Equal([Reading], lines, StringComparer.Ordinal);
        Assert.Equal(0, offers);
        Assert.Contains("Nothing waiting on you and no open PRs of yours.", page.EmptyLines!, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_refused_press_keeps_the_offer_and_says_why()
    {
        _f.Serve(List(unread: true));
        var page = await _f.Shown(Token);
        _f.Server.ReadPullsAnswer = RouteAnswer.Problem("reviews-repos", "not-in-profile");

        await page.PressRead(page.Offers[0], Token);

        Assert.Equal(2, page.Offers.Count);
        Assert.Equal(Reason, page.EmptyLines![0]);
        Assert.StartsWith("Couldn't add acme/app. ", page.EmptyLines[1], StringComparison.Ordinal);
    }
}
