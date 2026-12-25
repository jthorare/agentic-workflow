using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Projects read failure (#3063): no raw code in the error line, code kept for a tooltip, and Retry reads again.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsRetryTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_failed_read_drops_the_raw_code_from_the_message_and_keeps_it_for_the_tooltip()
    {
        var page = await _f.Shown(Token);
        _f.Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views have not caught up");

        await page.Refresh(Url, Token);

        Assert.Equal("Couldn't read the projects just now. The views have not caught up", page.Error);
        Assert.DoesNotContain("SND-API-011", page.Error, StringComparison.Ordinal);
        Assert.Equal("SND-API-011: The views have not caught up", page.ErrorDetail);
        Assert.Equal("Retry", page.RetryText);
    }

    [Fact]
    public async Task A_sindri_down_failure_says_sindri_isnt_answering_without_a_code()
    {
        var page = await _f.Shown(Token);
        _f.Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-UI-002", "connection refused");

        await page.Refresh(Url, Token);

        Assert.Equal("Couldn't read the projects just now. Sindri isn't answering. Try again in a moment.", page.Error);
        Assert.DoesNotContain("SND-UI-002", page.Error, StringComparison.Ordinal);
        Assert.Equal("SND-UI-002: connection refused", page.ErrorDetail);
    }

    [Fact]
    public async Task Retry_reads_the_list_again_and_clears_the_error_and_detail_when_it_succeeds()
    {
        var page = await _f.Shown(Token);
        _f.Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views have not caught up");
        await page.Refresh(Url, Token);
        _f.Serve("mixed");

        await page.Retry(Token);

        Assert.Equal(string.Empty, page.Error);
        Assert.Null(page.ErrorDetail);
        Assert.Equal(3, page.Groups.Count);
    }
}
