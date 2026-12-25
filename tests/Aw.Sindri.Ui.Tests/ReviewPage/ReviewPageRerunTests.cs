using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>"Run failed checks again" (issue 3099): offered for a failed GitHub Actions run, sent with the head on the screen.</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewPageRerunTests
{
    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_failed_actions_run_is_run_again_for_the_head_on_the_screen()
    {
        var page = await _f.Opened(Token);

        Assert.True(page.CanRerun);
        await page.RerunChecks(Token);

        Assert.Equal("a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", Assert.Single(_f.Server.ReviewReruns).Head);
        Assert.Equal("The failed checks are running again.", page.RerunText);
    }

    [Fact]
    public async Task A_check_that_is_not_from_actions_has_no_button()
    {
        var page = await _f.Opened("full", json =>
        {
            foreach (var panel in json["panels"]!.AsArray())
            {
                foreach (var run in panel!["data"]!["runs"]?.AsArray() ?? [])
                {
                    run!["app"] = "other-ci";
                }
            }
        }, Token);

        Assert.False(page.CanRerun);
    }

    [Fact]
    public async Task A_moved_pull_request_says_so()
    {
        _f.Server.ReviewRerunAnswer = new RouteAnswer(HttpStatusCode.OK, """{"outcome":"moved"}""");
        var page = await _f.Opened(Token);

        await page.RerunChecks(Token);

        Assert.StartsWith("The pull request has new commits.", page.RerunText, StringComparison.Ordinal);
    }
}
