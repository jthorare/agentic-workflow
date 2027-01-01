using System.Net;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;

namespace Aw.Forge.Tests.GitHub;

/// <summary>Running failed checks again (issue 2980): Actions runs its failed jobs again, another app is asked, and a "no" is said.</summary>
public sealed partial class GitHubForgeTests
{
    private const string Failed =
        """{"check_runs":[""" +
        """{"id":1,"name":"test","status":"completed","conclusion":"failure","app":{"slug":"github-actions"},"details_url":"https://github.com/acme/widgets/actions/runs/55/job/1"},""" +
        """{"id":2,"name":"lint","status":"completed","conclusion":"failure","app":{"slug":"github-actions"},"details_url":"https://github.com/acme/widgets/actions/runs/55/job/2"},""" +
        """{"id":3,"name":"scan","status":"completed","conclusion":"failure","app":{"slug":"scanner"},"details_url":"https://scanner.example/3"},""" +
        """{"id":4,"name":"build","status":"completed","conclusion":"success","app":{"slug":"github-actions"},"details_url":"https://github.com/acme/widgets/actions/runs/55/job/4"}]}""";

    [Fact]
    public async Task Rerun_asks_Actions_once_for_a_run_and_each_other_app_for_its_check()
    {
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", HttpStatusCode.OK, Failed)
            .On(HttpMethod.Post, "/repos/acme/widgets/actions/runs/55/rerun-failed-jobs", HttpStatusCode.Created, "{}")
            .On(HttpMethod.Post, "/repos/acme/widgets/check-runs/3/rerequest", HttpStatusCode.Created, "{}");
        var (forge, _, _) = Build(http);

        var rerun = await forge.RerunChecks(Pull(), "abc123", TestContext.Current.CancellationToken);

        Assert.Equal((3, 0), (rerun.Value.Taken, rerun.Value.Refused.Count));
    }

    [Fact]
    public async Task Rerun_that_GitHub_takes_in_part_names_the_checks_it_left_and_why()
    {
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", HttpStatusCode.OK, Failed)
            .On(HttpMethod.Post, "/repos/acme/widgets/actions/runs/55/rerun-failed-jobs", HttpStatusCode.Created, "{}")
            .On(HttpMethod.Post, "/repos/acme/widgets/check-runs/3/rerequest", HttpStatusCode.UnprocessableEntity, """{"message":"Not rerequestable"}""");
        var (forge, _, _) = Build(http);

        var rerun = await forge.RerunChecks(Pull(), "abc123", TestContext.Current.CancellationToken);

        Assert.Equal(2, rerun.Value.Taken);
        Assert.Equal(new RefusedCheck("scan", "Not rerequestable"), Assert.Single(rerun.Value.Refused));
    }

    [Fact]
    public async Task Rerun_that_GitHub_refuses_altogether_says_why()
    {
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", HttpStatusCode.OK, Failed)
            .On(HttpMethod.Post, "/repos/acme/widgets/", HttpStatusCode.Forbidden, """{"message":"Resource not accessible by personal access token"}""");
        var (forge, _, _) = Build(http);

        var rerun = await forge.RerunChecks(Pull(), "abc123", TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.Refused.Code, rerun.Error.Code);
        Assert.Contains("Resource not accessible", rerun.Error.Message, StringComparison.Ordinal);
    }
}
