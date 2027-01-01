using System.Net;
using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Credentials;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Kernel;
using Aw.Redaction;

namespace Aw.Forge.Tests.GitHub;

/// <summary>GitHubForge over a scripted HTTP handler: the transport, auth and error mapping, never the real API.</summary>
[Trait("Lane", "unit")]
public sealed partial class GitHubForgeTests
{
    private const string Secret = "sekret-value-0001";
    private static readonly ForgeRepo _repo = new("github.com", "acme", "widgets");

    private static ForgeRef Pull(string host = "github.com") => new(ForgeKind.GitHub, host, "acme", "widgets", 7);

    private static (GitHubForge Forge, StubHandler Http, CountingCredentials Credentials) Build(StubHandler? http = null, string? token = Secret, params string[] hosts)
    {
        var handler = http ?? new StubHandler();
        var credentials = new CountingCredentials(token);
        var allowed = new ForgeHosts(hosts.Length > 0 ? hosts : ["github.com"]);
        var forge = new GitHubForge(new GitHubApi(new HttpClient(handler), credentials, allowed), credentials, new GitPusher(Redactor.Default), Redactor.Default);
        return (forge, handler, credentials);
    }

    [Fact]
    public async Task A_host_outside_the_list_sends_nothing()
    {
        var (forge, http, _) = Build();

        var result = await forge.GetPull(Pull("evil.example"), TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(ForgeErrors.HostNotAllowed.Code, result.Error.Code);
        Assert.Empty(http.Seen);
        Assert.Equal(0, forge.RequestsSent);
    }

    [Fact]
    public async Task A_read_goes_to_the_api_host_with_a_bearer_token_and_version_headers()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.OK, "{\"default_branch\":\"trunk\"}");
        var (forge, _, _) = Build(http);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal("trunk", result.Value);
        var request = Assert.Single(http.Seen);
        Assert.Equal("https://api.github.com/repos/acme/widgets", request.Url.ToString());
        Assert.Equal("Bearer " + Secret, request.Authorization);
    }

    [Fact]
    public async Task An_enterprise_host_uses_its_own_api_path()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/api/v3/repos/acme/widgets", HttpStatusCode.OK, "{\"default_branch\":\"main\"}");
        var (forge, _, _) = Build(http, Secret, "git.corp.test");

        var result = await forge.DefaultBranch(new ForgeRepo("git.corp.test", "acme", "widgets"), TestContext.Current.CancellationToken);

        Assert.Equal("main", result.Value);
        Assert.Equal("https://git.corp.test/api/v3/repos/acme/widgets", Assert.Single(http.Seen).Url.ToString());
    }

    [Fact]
    public async Task A_missing_credential_is_AW_FORGE_003_and_sends_nothing()
    {
        var (forge, http, _) = Build(token: null);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.Unauthorized.Code, result.Error.Code);
        Assert.Empty(http.Seen);
    }

    [Fact]
    public async Task A_401_asks_the_credential_again_once_and_succeeds_with_the_new_token()
    {
        var http = new StubHandler().Sequence(HttpMethod.Get, "/repos/acme/widgets", (HttpStatusCode.Unauthorized, "{}"), (HttpStatusCode.OK, "{\"default_branch\":\"main\"}"));
        var (forge, _, credentials) = Build(http);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal("main", result.Value);
        Assert.Equal([false, true], credentials.Refreshes);
        Assert.Equal(2, http.Seen.Count);
    }

    [Fact]
    public async Task A_second_401_is_AW_FORGE_003_after_exactly_one_refresh_and_never_names_the_token()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Unauthorized, "{\"message\":\"Bad credentials\"}");
        var (forge, _, credentials) = Build(http);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.Unauthorized.Code, result.Error.Code);
        Assert.Equal([false, true], credentials.Refreshes);
        Assert.DoesNotContain(Secret, result.Error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_5xx_is_AW_FORGE_005(HttpStatusCode status)
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", status, "boom");
        var (forge, _, _) = Build(http);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.Unavailable.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_transport_failure_is_AW_FORGE_005()
    {
        var http = new StubHandler().Break(HttpMethod.Get, "/repos/acme/widgets");
        var (forge, _, _) = Build(http);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.Unavailable.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_429_is_AW_FORGE_006()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.TooManyRequests, "{}");
        var (forge, _, _) = Build(http);

        var result = await forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.RateLimited.Code, result.Error.Code);
    }

    [Fact]
    public async Task A_403_with_no_rate_limit_left_is_AW_FORGE_006_and_without_it_is_AW_FORGE_009()
    {
        var limited = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, "{}", ("X-RateLimit-Remaining", "0"));
        var plain = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, "{\"message\":\"Resource not accessible\"}");

        var first = await Build(limited).Forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);
        var second = await Build(plain).Forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.RateLimited.Code, first.Error.Code);
        Assert.Equal(ForgeErrors.Refused.Code, second.Error.Code);   // the repo turned the request away; the credential is fine
    }

    [Fact]
    public async Task A_403_with_Retry_After_is_AW_FORGE_006()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.Forbidden, "{\"message\":\"You have exceeded a secondary rate limit\"}", ("Retry-After", "60"));

        var result = await Build(http).Forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.RateLimited.Code, result.Error.Code);   // GitHub's secondary limit: no X-RateLimit-Remaining: 0, only Retry-After
    }

    [Fact]
    public async Task A_404_is_AW_FORGE_004_and_an_unexpected_4xx_is_AW_FORGE_007()
    {
        var missing = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}");
        var refused = new StubHandler().On(HttpMethod.Get, "/repos/acme/widgets", HttpStatusCode.UnprocessableEntity, "{\"message\":\"Validation Failed\"}");

        var first = await Build(missing).Forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);
        var second = await Build(refused).Forge.DefaultBranch(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.NotFound.Code, first.Error.Code);
        Assert.Equal(ForgeErrors.Rejected.Code, second.Error.Code);
    }

    [Fact]
    public async Task ListOpenHeads_reads_every_page_of_the_open_heads()
    {
        const string first = """[{"number":7,"draft":true,"created_at":"2026-12-01T09:00:00Z","head":{"ref":"feature","repo":{"full_name":"acme/widgets"}}},{"number":8,"draft":false,"head":{"ref":"feature","repo":{"full_name":"stranger/widgets"}}}]""";
        const string second = """[{"number":9,"draft":false,"head":{"ref":"gone","repo":null}}]""";
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls?state=open&per_page=100&page=2", HttpStatusCode.OK, second)
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls", HttpStatusCode.OK, first, ("Link", "<https://api.github.com/repos/acme/widgets/pulls?state=open&per_page=100&page=2>; rel=\"next\""));
        var (forge, _, _) = Build(http);

        var result = await forge.ListOpenHeads(_repo, TestContext.Current.CancellationToken);

        Assert.Equal(
            [
                new OpenHead(Pull(), "feature", "acme/widgets", Draft: true, new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)),
                new OpenHead(Pull() with { Number = 8 }, "feature", "stranger/widgets", Draft: false, OpenedAt: null),
                new OpenHead(Pull() with { Number = 9 }, "gone", HeadRepo: null, Draft: false, OpenedAt: null),
            ],
            result.Value);
        Assert.Equal(2, http.Seen.Count);
    }

    [Fact]
    public async Task GetPull_reads_the_pull_its_check_runs_and_the_latest_review_decision()
    {
        const string pull = """{"html_url":"https://github.com/acme/widgets/pull/7","title":"T","created_at":"2026-12-01T09:00:00Z","state":"open","draft":false,"merged":false,"mergeable":true,"user":{"login":"ada"},"base":{"ref":"main","sha":"b","repo":{"full_name":"acme/widgets","default_branch":"main"}},"head":{"ref":"feature","sha":"abc123","repo":{"full_name":"acme/widgets"}}}""";
        const string runs = """{"check_runs":[{"id":1,"name":"build","status":"completed","conclusion":"success"},{"id":2,"name":"lint","status":"completed","conclusion":"failure"}]}""";
        const string reviews = """[{"state":"APPROVED","user":{"login":"bob"}},{"state":"CHANGES_REQUESTED","user":{"login":"bob"}}]""";
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK, reviews)
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, pull)
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", HttpStatusCode.OK, runs);
        var (forge, _, _) = Build(http);

        var result = await forge.GetPull(Pull(), TestContext.Current.CancellationToken);

        var snapshot = result.Value;
        Assert.Equal(PullStatus.Open, snapshot.Status);
        Assert.Equal("ada", snapshot.Author);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), snapshot.OpenedAt);
        Assert.Equal("feature", snapshot.Head.Ref);
        Assert.False(snapshot.Head.Fork);
        Assert.True(snapshot.Base.IsDefault);
        Assert.Equal(ChecksState.Failing, snapshot.Checks.State);
        Assert.Equal(["lint"], snapshot.Checks.Failing);
        Assert.Equal("CHANGES_REQUESTED", snapshot.ReviewDecision);
    }

    [Fact]
    public async Task Check_runs_are_counted_as_passed_pending_and_failing()
    {
        const string pull = """{"html_url":"https://github.com/acme/widgets/pull/7","title":"T","state":"open","draft":false,"merged":false,"mergeable":true,"user":{"login":"ada"},"base":{"ref":"main","sha":"b","repo":{"full_name":"acme/widgets","default_branch":"main"}},"head":{"ref":"feature","sha":"abc123","repo":{"full_name":"acme/widgets"}}}""";
        const string runs = """{"check_runs":[{"id":1,"name":"a","status":"completed","conclusion":"success"},{"id":2,"name":"b","status":"completed","conclusion":"neutral"},{"id":3,"name":"c","status":"completed","conclusion":"skipped"},{"id":4,"name":"d","status":"queued","conclusion":null},{"id":5,"name":"e","status":"in_progress","conclusion":null},{"id":6,"name":"f","status":"completed","conclusion":"failure"}]}""";
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, pull)
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc123/check-runs", HttpStatusCode.OK, runs);
        var (forge, _, _) = Build(http);

        var checks = (await forge.GetPull(Pull(), TestContext.Current.CancellationToken)).Value.Checks;

        Assert.Equal((3, 2), (checks.Passed, checks.Pending));
        Assert.Equal(["f"], checks.Failing);
    }

    [Fact]
    public async Task A_review_list_is_followed_across_pages_on_the_same_origin_only()
    {
        const string link = "<https://api.github.com/repos/acme/widgets/pulls/7/reviews?per_page=100&page=2>; rel=\"next\"";
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews?per_page=100&page=2", HttpStatusCode.OK, """[{"state":"APPROVED","user":{"login":"bob"}}]""")
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK, "[]", ("Link", link))
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, """{"state":"open","head":{"ref":"f","sha":"abc"},"base":{"ref":"main"}}""")
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc/check-runs", HttpStatusCode.OK, """{"check_runs":[]}""");
        var (forge, _, _) = Build(http);

        var result = await forge.GetPull(Pull(), TestContext.Current.CancellationToken);

        Assert.Equal("APPROVED", result.Value.ReviewDecision);
        Assert.Equal(ChecksState.None, result.Value.Checks.State);
    }

    [Fact]
    public async Task A_merge_maps_200_to_Merged_409_to_HeadMoved_and_405_to_Blocked_with_the_reason()
    {
        var request = new MergeRequest(Pull(), MergeMethod.Squash, "abc123");
        var merged = new StubHandler().On(HttpMethod.Put, "/repos/acme/widgets/pulls/7/merge", HttpStatusCode.OK, """{"sha":"def456","merged":true}""");
        var moved = new StubHandler().On(HttpMethod.Put, "/repos/acme/widgets/pulls/7/merge", HttpStatusCode.Conflict, """{"message":"Head branch was modified"}""");
        var blocked = new StubHandler().On(HttpMethod.Put, "/repos/acme/widgets/pulls/7/merge", HttpStatusCode.MethodNotAllowed, """{"message":"Required status check is expected"}""");

        var first = (await Build(merged).Forge.Merge(request, TestContext.Current.CancellationToken)).Value;
        var second = (await Build(moved).Forge.Merge(request, TestContext.Current.CancellationToken)).Value;
        var third = (await Build(blocked).Forge.Merge(request, TestContext.Current.CancellationToken)).Value;

        Assert.Equal((MergeStatus.Merged, "def456"), (first.Status, first.MergedSha));
        Assert.Equal(MergeStatus.HeadMoved, second.Status);
        Assert.Equal(MergeStatus.Blocked, third.Status);
        Assert.Equal("Required status check is expected", third.Reason);
    }

    [Fact]
    public async Task A_merge_sends_the_expected_head_as_the_sha_precondition()
    {
        var handler = new RecordingBodyHandler();
        var credentials = new CountingCredentials(Secret);
        var forge = new GitHubForge(new GitHubApi(new HttpClient(handler), credentials, new ForgeHosts(["github.com"])), credentials, new GitPusher(Redactor.Default), Redactor.Default);

        _ = await forge.Merge(new MergeRequest(Pull(), MergeMethod.Rebase, "abc123"), TestContext.Current.CancellationToken);

        Assert.Contains("\"sha\":\"abc123\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"merge_method\":\"rebase\"", handler.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckLog_returns_the_scrubbed_tail_of_the_named_check_and_AW_FORGE_004_for_an_unknown_one()
    {
        var output = new string('x', ForgeLimits.LogExcerptCharacters + 500) + " tail-line";
        var runs = "{\"check_runs\":[{\"id\":1,\"name\":\"build\",\"status\":\"completed\",\"conclusion\":\"failure\",\"output\":{\"title\":\"\",\"summary\":\"\",\"text\":\"" + output + "\"}}]}";
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, """{"state":"open","head":{"ref":"f","sha":"abc"},"base":{"ref":"main"}}""")
            .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc/check-runs", HttpStatusCode.OK, runs);
        var (forge, _, _) = Build(http);

        var log = await forge.CheckLog(Pull(), "build", TestContext.Current.CancellationToken);
        var unknown = await forge.CheckLog(Pull(), "nope", TestContext.Current.CancellationToken);

        Assert.True(log.Value.Lines.Length <= ForgeLimits.LogExcerptCharacters);
        Assert.EndsWith("tail-line", log.Value.Lines, StringComparison.Ordinal);
        Assert.Equal(ForgeErrors.NotFound.Code, unknown.Error.Code);
    }

    private static StubHandler Checks(params string[] runs) => new StubHandler()
        .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7", HttpStatusCode.OK, """{"state":"open","head":{"ref":"f","sha":"abc"},"base":{"ref":"main"}}""")
        .On(HttpMethod.Get, "/repos/acme/widgets/commits/abc/check-runs", HttpStatusCode.OK, "{\"check_runs\":[" + string.Join(',', runs) + "]}");

    private static string ActionsRun(string id, string conclusion) =>
        $$$"""{"id":{{{id}}},"name":"build","status":"completed","conclusion":"{{{conclusion}}}","app":{"slug":"github-actions"},"output":{"title":"","summary":"","text":""}}""";

    [Fact]
    public async Task CheckLog_of_a_GitHub_Actions_run_is_the_failed_jobs_log_up_to_its_last_error()
    {
        var token = "ghp_" + new string('a', 36);   // built so that no scanner reads it as a real one
        var log = "compiling\nerror CS1002: ; expected\ntoken " + token + "\n##[error]Process completed with exit code 1.\nPost job cleanup.\n" + new string('x', ForgeLimits.LogExcerptCharacters);
        var http = Checks(ActionsRun("1", "cancelled"), ActionsRun("2", "failure"))
            .OnRaw(HttpMethod.Get, "/repos/acme/widgets/actions/jobs/2/logs", System.Text.Encoding.UTF8.GetBytes(log));
        var (forge, _, _) = Build(http);

        var excerpt = await forge.CheckLog(Pull(), "build", TestContext.Current.CancellationToken);

        Assert.StartsWith("compiling\nerror CS1002", excerpt.Value.Lines, StringComparison.Ordinal);
        Assert.EndsWith("exit code 1.", excerpt.Value.Lines, StringComparison.Ordinal);
        Assert.DoesNotContain(token, excerpt.Value.Lines, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CheckLog_of_a_job_whose_log_is_gone_is_AW_FORGE_004()
    {
        var http = Checks(ActionsRun("2", "failure")).On(HttpMethod.Get, "/repos/acme/widgets/actions/jobs/2/logs", HttpStatusCode.Gone, """{"message":"Gone"}""");
        var (forge, _, _) = Build(http);

        var excerpt = await forge.CheckLog(Pull(), "build", TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.NotFound.Code, excerpt.Error.Code);
    }

    [Fact]
    public async Task Push_refuses_a_remote_that_is_not_https_or_carries_credentials_and_one_outside_the_hosts()
    {
        var (forge, http, credentials) = Build();
        var cancel = TestContext.Current.CancellationToken;

        var plain = await forge.Push(new PushRequest(RepoDir: "/x", Sha: new string('a', 40), Remote: "http://github.com/acme/widgets.git", Branch: "main", LeaseSha: null), cancel);
        var withUser = await forge.Push(new PushRequest(RepoDir: "/x", Sha: new string('a', 40), Remote: "https://user:" + "pw@github.com/acme/widgets.git", Branch: "main", LeaseSha: null), cancel);
        var elsewhere = await forge.Push(new PushRequest(RepoDir: "/x", Sha: new string('a', 40), Remote: "https://evil.example/acme/widgets.git", Branch: "main", LeaseSha: null), cancel);

        Assert.Equal(ForgeErrors.Invalid.Code, plain.Error.Code);
        Assert.Equal(ForgeErrors.Invalid.Code, withUser.Error.Code);
        Assert.Equal(ForgeErrors.HostNotAllowed.Code, elsewhere.Error.Code);
        Assert.Empty(http.Seen);
        Assert.Empty(credentials.Refreshes);
    }

    [Fact]
    public void Parse_uses_the_github_kind_and_the_allowed_hosts()
    {
        var (forge, _, _) = Build();

        var ok = forge.Parse("https://github.com/acme/widgets/pull/7");
        var refused = forge.Parse("https://gitlab.com/acme/widgets/pull/7");

        Assert.Equal(ForgeKind.GitHub, ok.Value.Forge);
        Assert.Equal(ForgeErrors.HostNotAllowed.Code, refused.Error.Code);
    }

    private sealed class CountingCredentials(string? token) : ICredentialSource
    {
        internal List<bool> Refreshes { get; } = [];

        public ValueTask<Result<string>> Token(string host, bool refresh, CancellationToken cancellationToken)
        {
            Refreshes.Add(refresh);
            return ValueTask.FromResult(token is null
                ? Results.Failure<string>(ForgeErrors.Unauthorized.With("no token"))
                : Results.Success(token));
        }
    }

    private sealed class RecordingBodyHandler : HttpMessageHandler
    {
        internal string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"sha\":\"s\"}") };
        }
    }

    [Fact]
    public async Task A_thread_carries_its_replies_with_their_authors_oldest_first()
    {
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/comments", HttpStatusCode.OK,
                "[{\"id\":1,\"body\":\"why?\",\"path\":\"a.cs\",\"position\":3,\"line\":4,\"side\":\"LEFT\",\"created_at\":\"2026-10-01T10:00:00Z\",\"user\":{\"login\":\"rev\"}},"
                + "{\"id\":3,\"in_reply_to_id\":1,\"body\":\"second\",\"created_at\":\"2026-10-01T12:00:00Z\",\"user\":{\"login\":\"rev\"}},"
                + "{\"id\":2,\"in_reply_to_id\":1,\"body\":\"first\",\"created_at\":\"2026-10-01T11:00:00Z\",\"user\":{\"login\":\"me\"}}]")
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Get, "/repos/acme/widgets/issues/7/comments", HttpStatusCode.OK, "[]")
            .On(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "{\"data\":{\"repository\":{\"pullRequest\":{\"reviewThreads\":{\"nodes\":[]}}}}}");
        var (forge, _, _) = Build(http);

        var thread = Assert.Single((await forge.ListThreads(Pull(), TestContext.Current.CancellationToken)).Value);

        Assert.True(thread.OnOldSide);
        Assert.Equal([("me", "first"), ("rev", "second")], thread.Replies.Select(static r => (r.Author, r.Body)));
    }

    [Fact]
    public async Task Threads_are_ordered_by_creation_across_kinds_and_carry_line_edit_time_and_link()
    {
        var http = new StubHandler()
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/comments", HttpStatusCode.OK,
                "[{\"id\":1,\"body\":\"fix\",\"path\":\"a.cs\",\"position\":3,\"line\":null,\"original_line\":12,\"created_at\":\"2026-10-01T10:00:00Z\",\"updated_at\":\"2026-10-01T10:30:00Z\",\"html_url\":\"https://github.com/acme/widgets/pull/7#discussion_r1\",\"author_association\":\"MEMBER\",\"user\":{\"login\":\"rev\",\"type\":\"User\"}}]")
            .On(HttpMethod.Get, "/repos/acme/widgets/pulls/7/reviews", HttpStatusCode.OK,
                "[{\"id\":2,\"body\":\"LGTM\",\"submitted_at\":\"2026-10-01T11:00:00Z\",\"html_url\":\"https://github.com/acme/widgets/pull/7#pullrequestreview-2\",\"author_association\":\"MEMBER\",\"user\":{\"login\":\"rev\",\"type\":\"User\"}}]")
            .On(HttpMethod.Get, "/repos/acme/widgets/issues/7/comments", HttpStatusCode.OK,
                "[{\"id\":3,\"body\":\"hi\",\"created_at\":\"2026-10-01T09:00:00Z\",\"updated_at\":\"2026-10-01T09:00:00Z\",\"html_url\":\"https://github.com/acme/widgets/pull/7#issuecomment-3\",\"author_association\":\"NONE\",\"user\":{\"login\":\"someone\",\"type\":\"User\"}}]")
            .On(HttpMethod.Post, "/graphql", HttpStatusCode.OK, "{\"data\":{\"repository\":{\"pullRequest\":{\"reviewThreads\":{\"nodes\":[]}}}}}");
        var (forge, _, _) = Build(http);

        var threads = (await forge.ListThreads(Pull(), TestContext.Current.CancellationToken)).Value;

        Assert.Equal(["comment:3", "thread:1", "review:2"], threads.Select(t => t.Key), StringComparer.Ordinal);
        Assert.Null(threads[0].Line);
        Assert.Null(threads[0].EditedAt);
        Assert.Equal(12, threads[1].Line);
        Assert.Equal(new DateTimeOffset(2026, 10, 1, 10, 30, 0, TimeSpan.Zero), threads[1].EditedAt);
        Assert.Equal("https://github.com/acme/widgets/pull/7#discussion_r1", threads[1].Url);
        Assert.Equal(new DateTimeOffset(2026, 10, 1, 11, 0, 0, TimeSpan.Zero), threads[2].CreatedAt);
    }

    [Fact]
    public async Task Self_reads_the_login_once()
    {
        var http = new StubHandler().On(HttpMethod.Get, "/user", HttpStatusCode.OK, "{\"login\":\"sindri-bot\"}");
        var (forge, _, _) = Build(http);

        var first = await forge.Self(TestContext.Current.CancellationToken);
        var second = await forge.Self(TestContext.Current.CancellationToken);

        Assert.Equal("sindri-bot", first.Value);
        Assert.Equal("sindri-bot", second.Value);
        _ = Assert.Single(http.Seen);
    }

    [Fact]
    public async Task Open_applies_labels_after_the_create()
    {
        var http = new StubHandler()
            .On(HttpMethod.Post, "/repos/acme/widgets/pulls", HttpStatusCode.Created, "{\"number\":7}")
            .On(HttpMethod.Post, "/repos/acme/widgets/issues/7/labels", HttpStatusCode.OK, "[]");
        var (forge, _, _) = Build(http);

        var opened = await forge.OpenPull(new OpenPullRequest(_repo, "feature", "main", new string('a', 40), "T", "B", Draft: false, Labels: ["area:forge"]), TestContext.Current.CancellationToken);

        Assert.Equal(7, opened.Value.Number);
        Assert.Equal(["/repos/acme/widgets/pulls", "/repos/acme/widgets/issues/7/labels"], http.Seen.Select(r => r.Url.AbsolutePath), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_label_the_forge_refuses_does_not_fail_the_open()
    {
        var http = new StubHandler()
            .On(HttpMethod.Post, "/repos/acme/widgets/pulls", HttpStatusCode.Created, "{\"number\":7}")
            .On(HttpMethod.Post, "/repos/acme/widgets/issues/7/labels", HttpStatusCode.Forbidden, "{\"message\":\"nope\"}");
        var (forge, _, _) = Build(http);

        var opened = await forge.OpenPull(new OpenPullRequest(_repo, "feature", "main", new string('a', 40), "T", "B", Draft: false, Labels: ["area:forge"]), TestContext.Current.CancellationToken);

        Assert.True(opened.IsSuccess);
        Assert.Equal(7, opened.Value.Number);
    }

    [Fact]
    public async Task Open_without_labels_sends_no_label_request()
    {
        var http = new StubHandler().On(HttpMethod.Post, "/repos/acme/widgets/pulls", HttpStatusCode.Created, "{\"number\":7}");
        var (forge, _, _) = Build(http);

        _ = await forge.OpenPull(new OpenPullRequest(_repo, "feature", "main", new string('a', 40), "T", "B", Draft: false), TestContext.Current.CancellationToken);

        _ = Assert.Single(http.Seen);
    }
}
