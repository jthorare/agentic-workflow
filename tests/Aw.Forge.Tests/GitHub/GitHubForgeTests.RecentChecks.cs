using System.Net;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;

namespace Aw.Forge.Tests.GitHub;

public sealed partial class GitHubForgeTests
{
    private static string History(string target) => "{\"data\":{\"repository\":{\"ref\":{\"target\":{\"history\":{\"nodes\":[" + target + "]}}}}}}";

    private static string Commit(char sha, bool more, string contexts) =>
        $"{{\"oid\":\"{new string(sha, 40)}\",\"statusCheckRollup\":{{\"contexts\":{{\"pageInfo\":{{\"hasNextPage\":{(more ? "true" : "false")}}},\"nodes\":[{contexts}]}}}}}}";

    [Fact]
    public async Task Recent_checks_are_one_query_of_the_named_branch()
    {
        const string Run = "{\"__typename\":\"CheckRun\",\"name\":\"build\",\"status\":\"COMPLETED\",\"conclusion\":\"TIMED_OUT\",\"completedAt\":\"2026-10-01T09:00:00Z\",\"checkSuite\":{\"app\":{\"slug\":\"github-actions\"}}}";
        const string Running = "{\"__typename\":\"CheckRun\",\"name\":\"test\",\"status\":\"IN_PROGRESS\",\"conclusion\":null,\"completedAt\":null,\"checkSuite\":{\"app\":null}}";
        const string Status = "{\"__typename\":\"StatusContext\",\"context\":\"ci/legacy\",\"state\":\"ERROR\",\"createdAt\":\"2026-10-01T08:00:00Z\"}";
        var bare = "{\"oid\":\"" + new string('c', 40) + "\",\"statusCheckRollup\":null}";
        var http = new StubHandler().On(HttpMethod.Post, "/graphql", HttpStatusCode.OK, History(Commit('b', more: true, Running) + "," + Commit('a', more: false, Run + "," + Status) + "," + bare));
        var (forge, _, _) = Build(http);

        var commits = (await forge.RecentChecks(_repo, "release/1", TestContext.Current.CancellationToken)).Value;

        Assert.Equal([new string('b', 40), new string('a', 40), new string('c', 40)], commits.Select(c => c.Sha), StringComparer.Ordinal);
        Assert.Equal([true, false, false], commits.Select(c => c.Truncated));
        Assert.Equal([new CheckRun("test", App: null, "pending", new string('b', 40))], commits[0].Runs);
        Assert.Equal(
            [
                new CheckRun("build", "github-actions", "timed_out", new string('a', 40), new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero)),
                new CheckRun("ci/legacy", App: null, "failure", new string('a', 40), new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero)),
            ],
            commits[1].Runs);
        Assert.Empty(commits[2].Runs);
        Assert.Contains("\"refs/heads/release/1\"", Assert.Single(http.Sent).Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"data\":{\"repository\":{\"ref\":null}}}", "AW-FORGE-004")]
    [InlineData("{\"data\":{\"repository\":null},\"errors\":[{\"message\":\"no\"}]}", null)]
    [InlineData("{\"data\":{}}", null)]
    public async Task A_reply_without_the_history_is_an_error(string body, string? code)
    {
        var (forge, _, _) = Build(new StubHandler().On(HttpMethod.Post, "/graphql", HttpStatusCode.OK, body));

        var result = await forge.RecentChecks(_repo, "main", TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(code ?? ForgeErrors.Rejected.Code, result.Error.Code);
    }
}
