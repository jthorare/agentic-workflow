using System.Net;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Infrastructure.GitHub;

namespace Aw.Forge.Tests.GitHub;

/// <summary>Which of several runs of one check on a head counts (#6883): the newest, where one check is a job of one workflow.</summary>
public sealed partial class GitHubForgeTests
{
    private const string SameWorkflow = """{"workflow_runs":[{"check_suite_id":10,"workflow_id":5,"event":"pull_request"},{"check_suite_id":20,"workflow_id":5,"event":"pull_request"}]}""";
    private const string OtherWorkflow = """{"workflow_runs":[{"check_suite_id":10,"workflow_id":5,"event":"pull_request"},{"check_suite_id":20,"workflow_id":6,"event":"pull_request"}]}""";
    private const string OtherEvent = """{"workflow_runs":[{"check_suite_id":10,"workflow_id":5,"event":"pull_request"},{"check_suite_id":20,"workflow_id":5,"event":"push"}]}""";

    private static string SuiteRun(int id, int suite, string conclusion, string name = "PR description")
    {
        var (status, ended) = conclusion.Length == 0 ? ("in_progress", "null") : ("completed", $"\"{conclusion}\"");
        return Inv.S($$$"""{"id":{{{id}}},"name":"{{{name}}}","status":"{{{status}}}","conclusion":{{{ended}}},"app":{"slug":"github-actions"},"check_suite":{"id":{{{suite}}}}}""");
    }

    private static StubHandler HeadWith(params string[] runs) => new StubHandler()
        .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK, "[]")
        .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, """{"state":"open","head":{"ref":"f","sha":"abc123"},"base":{"ref":"main"}}""")
        .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", HttpStatusCode.OK, $$"""{"check_runs":[{{string.Join(',', runs)}}]}""");

    private static async Task<ChecksSummary> ChecksOf(StubHandler http)
    {
        var (forge, _, _) = Build(http);
        return (await forge.GetPull(Pull(), TestContext.Current.CancellationToken)).Value.Checks;
    }

    [Theory]
    [InlineData("cancelled", "success", ChecksState.Passing)]
    [InlineData("failure", "success", ChecksState.Passing)]
    [InlineData("cancelled", "", ChecksState.Pending)]
    [InlineData("success", "failure", ChecksState.Failing)]
    public async Task Of_several_runs_of_one_check_only_the_newest_counts(string older, string newer, ChecksState state)
    {
        var checks = await ChecksOf(HeadWith(SuiteRun(2, 20, newer), SuiteRun(1, 10, older)).On(HttpMethod.Get, "/repos/acme/widgets/actions/runs?head_sha=abc123", HttpStatusCode.OK, SameWorkflow));

        Assert.Equal(state, checks.State);
        Assert.Equal(newer.Length == 0 ? "pending" : newer, Assert.Single(checks.Runs!, r => older != "success" || r.Conclusion != "success").Conclusion);
    }

    [Theory]
    [InlineData("failure", "cancelled")]
    [InlineData("failure", "skipped")]
    [InlineData("failure", "neutral")]
    [InlineData("failure", "stale")]
    [InlineData("timed_out", "skipped")]
    [InlineData("cancelled", "skipped")]
    [InlineData("cancelled", "neutral")]
    public async Task A_newer_run_that_proved_nothing_replaces_no_red_or_cancelled_one(string older, string newer)
    {
        var checks = await ChecksOf(HeadWith(SuiteRun(2, 20, newer), SuiteRun(1, 10, older)).On(HttpMethod.Get, "/repos/acme/widgets/actions/runs?head_sha=abc123", HttpStatusCode.OK, SameWorkflow));

        Assert.Equal(ChecksState.Failing, checks.State);
        Assert.Contains(checks.Runs!, r => r.Conclusion == older);
    }

    [Theory]
    [InlineData("failure", OtherWorkflow)]
    [InlineData("cancelled", OtherWorkflow)]
    [InlineData("failure", OtherEvent)]
    [InlineData("cancelled", OtherEvent)]
    public async Task A_newer_run_of_another_workflow_or_event_with_the_same_job_name_hides_nothing(string older, string workflows)
    {
        var checks = await ChecksOf(HeadWith(SuiteRun(1, 10, older), SuiteRun(2, 20, "success")).On(HttpMethod.Get, "/repos/acme/widgets/actions/runs?head_sha=abc123", HttpStatusCode.OK, workflows));

        Assert.Equal((ChecksState.Failing, 2), (checks.State, checks.Runs!.Count));
    }

    [Fact]
    public async Task When_the_workflows_cannot_be_read_every_run_still_counts()
    {
        var checks = await ChecksOf(HeadWith(SuiteRun(1, 10, "failure"), SuiteRun(2, 20, "success")).On(HttpMethod.Get, "/repos/acme/widgets/actions/runs", HttpStatusCode.Forbidden, """{"message":"Resource not accessible"}"""));

        Assert.Equal((ChecksState.Failing, 2), (checks.State, checks.Runs!.Count));
    }

    [Fact]
    public async Task The_workflows_are_read_only_when_a_red_run_may_have_been_replaced()
    {
        var http = HeadWith(SuiteRun(1, 10, "success"), SuiteRun(2, 20, "success"), SuiteRun(3, 20, "failure", "unit"));

        _ = await ChecksOf(http);

        Assert.DoesNotContain(http.Seen, static s => s.Url.AbsolutePath.EndsWith("/actions/runs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """[{"message":"The job has exceeded the maximum execution time of 45m0s"},{"message":"The operation was canceled."}]""", "timed_out")]
    [InlineData(HttpStatusCode.OK, """[{"message":"The operation was canceled."}]""", "cancelled")]
    [InlineData(HttpStatusCode.OK, "[]", "cancelled")]
    [InlineData(HttpStatusCode.Forbidden, """{"message":"Resource not accessible"}""", "cancelled")]
    public async Task A_cancelled_run_that_ran_past_its_time_limit_is_a_timed_out_one(HttpStatusCode status, string notes, string conclusion)
    {
        var checks = await ChecksOf(HeadWith(SuiteRun(1, 10, "cancelled"), SuiteRun(2, 10, "success", "unit")).On(HttpMethod.Get, "/repos/acme/widgets/check-runs/1/annotations", status, notes));

        Assert.Equal(conclusion, Assert.Single(checks.Runs!, static r => r.Name == "PR description").Conclusion);
        Assert.Equal(ChecksState.Failing, checks.State);
    }
}
