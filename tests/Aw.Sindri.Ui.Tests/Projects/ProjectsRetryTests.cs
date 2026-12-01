using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page after a failed read or with a failing source (issue 3063): a plain sentence, the code kept for the tooltip, and one Try again that reads again.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsRetryTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_failed_read_says_it_in_a_plain_sentence_and_keeps_the_code_for_the_tooltip()
    {
        var page = await _f.Shown(Token);
        _f.Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views have not caught up");

        await page.Refresh(Url, Token);

        Assert.Equal("Couldn't read the projects just now.", page.Error);
        Assert.Contains("SND-API-011", page.ErrorDetail, StringComparison.Ordinal);
        Assert.True(page.ShowsRetry);
    }

    [Fact]
    public async Task Try_again_after_the_api_recovers_shows_the_list_and_hides_itself()
    {
        var page = await _f.Shown(Token);
        _f.Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views have not caught up");
        await page.Refresh(Url, Token);
        _f.Serve("mixed");

        await page.Retry(Token);

        Assert.Equal((string.Empty, string.Empty, false), (page.Error, page.ErrorDetail, page.ShowsRetry));
        Assert.Equal(3, page.Groups.Count);
    }

    [Fact]
    public async Task A_failing_source_offers_Try_again_and_pressing_it_reads_again()
    {
        _f.Serve("linear-failing");
        var page = await _f.Shown(Token);
        var reads = _f.Server.ProjectsCalls;

        Assert.True(page.FreshnessFailing);
        Assert.True(page.ShowsRetry);
        await page.Retry(Token);

        Assert.Equal(reads + 1, _f.Server.ProjectsCalls);
    }

    [Fact]
    public async Task A_healthy_list_offers_no_Try_again()
    {
        var page = await _f.Shown(Token);

        Assert.False(page.ShowsRetry);
    }
}
