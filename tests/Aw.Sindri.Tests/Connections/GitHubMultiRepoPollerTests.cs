using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Connections.Polling;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>
/// Account-level GitHub connections (no <c language="text">connection.Config["repo"]</c>) resolve repos from
/// <c language="text">context.sources.github.repos</c>, track per-repo cursors inside <c language="text">{"repos":{...}}</c>,
/// and merge events across repos for feed and pull-state event kinds.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class GitHubMultiRepoPollerTests
{
    private const string RepoA = "jthorare/agentic-workflow";
    private const string RepoB = "vitalizecare/web-app";
    private const string Before = "2026-11-08T09:00:00Z";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pr_merged_polls_all_profile_repos_merges_events_in_order_and_persists_per_repo_cursors()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.AddEvent(RepoA, ProviderFixtures.GitHubPrMerged("1001", RepoA, 12, "Fix A", "ada", "2026-11-08T10:02:00Z"));
        handler.AddEvent(RepoB, ProviderFixtures.GitHubPrMerged("2001", RepoB, 34, "Fix B", "bob", "2026-11-08T10:01:00Z"));
        using var rig = Rig.Create(handler, RepoB, RepoA, "JTHORARE/agentic-workflow", "not-a-repo");

        // First poll baselines both repos independently and stores per-repo cursors.
        var baseline = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrMerged, cursor: null, Token);
        Assert.True(baseline.IsSuccess, baseline.IsError ? baseline.Error.ToString() : null);
        Assert.Empty(baseline.Value.Events);
        var baselineMap = ParseCursorMap(baseline.Value.NextCursor);
        Assert.Equal("2026-11-08T10:02:00Z", baselineMap[RepoA]);
        Assert.Equal("2026-11-08T10:01:00Z", baselineMap[RepoB]);

        // Poll from earlier per-repo cursors: returns merged events sorted by OccurredAt (RepoB 10:01 then RepoA 10:02).
        var priorCursor = CursorJson((RepoA, Before), (RepoB, Before));
        var polled = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrMerged, priorCursor, Token);
        Assert.True(polled.IsSuccess);
        Assert.Equal(2, polled.Value.Events.Count);
        Assert.Equal("github:2001", polled.Value.Events[0].DeliveryKey);
        Assert.Equal(RepoB, polled.Value.Events[0].Fields["repo"]);
        Assert.Equal("github:1001", polled.Value.Events[1].DeliveryKey);
        Assert.Equal(RepoA, polled.Value.Events[1].Fields["repo"]);

        var nextMap = ParseCursorMap(polled.Value.NextCursor);
        Assert.Equal("2026-11-08T10:02:00Z", nextMap[RepoA]);
        Assert.Equal("2026-11-08T10:01:00Z", nextMap[RepoB]);
    }

    [Fact]
    public async Task Pr_comment_polls_all_profile_repos_on_account_level_connection()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.AddEvent(RepoA, GitHubFeedFixtures.ReviewComment("3001", RepoA, 10, "alice", "Please add a test", 901, inReplyTo: null, "2026-11-08T10:05:00Z"));
        handler.AddEvent(RepoB, GitHubFeedFixtures.ReviewComment("3002", RepoB, 20, "bob", "Looks off by one", 902, inReplyTo: null, "2026-11-08T10:03:00Z"));
        using var rig = Rig.Create(handler, RepoA, RepoB);

        var priorCursor = CursorJson((RepoA, Before), (RepoB, Before));
        var polled = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrComment, priorCursor, Token);

        Assert.True(polled.IsSuccess);
        Assert.Equal(2, polled.Value.Events.Count);
        Assert.Equal("github:3002", polled.Value.Events[0].DeliveryKey);
        Assert.Equal(RepoB, polled.Value.Events[0].Fields["repo"]);
        Assert.Equal("github:3001", polled.Value.Events[1].DeliveryKey);
        Assert.Equal(RepoA, polled.Value.Events[1].Fields["repo"]);
    }

    [Fact]
    public async Task Pr_checks_tracks_per_repo_pull_state_cursors_independently()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.SetOpenPulls(RepoA, GitHubFeedFixtures.OpenPull(RepoA, 11, "sha-a1", "2026-11-08T10:00:00Z"));
        handler.SetCheckRuns(RepoA, "sha-a1", GitHubFeedFixtures.CheckRuns(("build", "in_progress", null, null)));
        handler.SetOpenPulls(RepoB, GitHubFeedFixtures.OpenPull(RepoB, 22, "sha-b1", "2026-11-08T10:00:00Z"));
        handler.SetCheckRuns(RepoB, "sha-b1", GitHubFeedFixtures.CheckRuns(("test", "in_progress", null, null)));
        using var rig = Rig.Create(handler, RepoA, RepoB);

        var baseline = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrChecks, cursor: null, Token);
        Assert.True(baseline.IsSuccess);
        Assert.Empty(baseline.Value.Events);

        // RepoA goes red while RepoB stays in progress.
        handler.SetCheckRuns(RepoA, "sha-a1", GitHubFeedFixtures.CheckRuns(("build", "completed", "failure", "2026-11-08T10:02:00Z")));
        var poll1 = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrChecks, baseline.Value.NextCursor, Token);
        var redA = Assert.Single(poll1.Value.Events);
        Assert.Equal(RepoA, redA.Fields["repo"]);
        Assert.Equal("red", redA.Fields["conclusion"]);

        // Next poll: RepoA stays red (no repeat), RepoB finishes red (fires once).
        handler.SetCheckRuns(RepoB, "sha-b1", GitHubFeedFixtures.CheckRuns(("test", "completed", "failure", "2026-11-08T10:04:00Z")));
        var poll2 = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrChecks, poll1.Value.NextCursor, Token);
        var redB = Assert.Single(poll2.Value.Events);
        Assert.Equal(RepoB, redB.Fields["repo"]);
        Assert.Equal("red", redB.Fields["conclusion"]);

        // Third poll with no changes fires nothing.
        var poll3 = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrChecks, poll2.Value.NextCursor, Token);
        Assert.Empty(poll3.Value.Events);
    }

    [Fact]
    public async Task Pr_conflict_tracks_per_repo_mergeable_state_cursors_independently()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.SetOpenPulls(RepoA, GitHubFeedFixtures.OpenPull(RepoA, 5, "sha-a", "2026-11-08T10:00:00Z"));
        handler.SetPull(RepoA, 5, GitHubFeedFixtures.OpenPull(RepoA, 5, "sha-a", "2026-11-08T10:00:00Z", mergeableState: "clean"));
        handler.SetOpenPulls(RepoB, GitHubFeedFixtures.OpenPull(RepoB, 9, "sha-b", "2026-11-08T10:00:00Z"));
        handler.SetPull(RepoB, 9, GitHubFeedFixtures.OpenPull(RepoB, 9, "sha-b", "2026-11-08T10:00:00Z", mergeableState: "clean"));
        using var rig = Rig.Create(handler, RepoA, RepoB);

        var baseline = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrConflict, cursor: null, Token);
        Assert.Empty(baseline.Value.Events);

        // RepoB turns dirty; RepoA stays clean.
        handler.SetPull(RepoB, 9, GitHubFeedFixtures.OpenPull(RepoB, 9, "sha-b", "2026-11-08T10:15:00Z", mergeableState: "dirty"));
        var poll = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrConflict, baseline.Value.NextCursor, Token);

        var conflict = Assert.Single(poll.Value.Events);
        Assert.Equal(EventKind.GitHubPrConflict, conflict.Kind);
        Assert.Equal(RepoB, conflict.Fields["repo"]);
        Assert.Equal("9", conflict.Fields["number"]);
    }

    [Fact]
    public async Task Missing_repo_and_empty_profile_repos_returns_SND_CONN_012()
    {
        using var handler = new MultiRepoGitHubHandler();
        using var rig = Rig.Create(handler);

        var polled = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrMerged, cursor: null, Token);

        Assert.True(polled.IsError);
        Assert.Equal(SindriErrors.ConnectionProviderChanged.Code, polled.Error.Code);
        Assert.Contains("context.sources.github.repos", polled.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Partial_repo_failure_preserves_succeeded_events_and_failed_repo_cursor()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.AddEvent(RepoA, ProviderFixtures.GitHubPrMerged("5001", RepoA, 1, "Ship A", "ada", "2026-11-08T10:05:00Z"));
        handler.FailRepo(RepoB, HttpStatusCode.BadRequest);
        using var rig = Rig.Create(handler, RepoA, RepoB);

        var priorCursor = CursorJson((RepoA, Before), (RepoB, "2026-11-08T08:00:00Z"));
        var polled = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrMerged, priorCursor, Token);

        Assert.True(polled.IsSuccess);
        Assert.False(polled.Value.RateLimited);
        Assert.Equal("github:5001", Assert.Single(polled.Value.Events).DeliveryKey);
        var nextMap = ParseCursorMap(polled.Value.NextCursor);
        Assert.Equal("2026-11-08T10:05:00Z", nextMap[RepoA]);
        Assert.Equal("2026-11-08T08:00:00Z", nextMap[RepoB]);
    }

    [Fact]
    public async Task Legacy_plain_cursor_falls_back_cleanly_to_per_repo_baseline()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.AddEvent(RepoA, ProviderFixtures.GitHubPrMerged("6001", RepoA, 1, "Old", "ada", "2026-11-08T10:05:00Z"));
        using var rig = Rig.Create(handler, RepoA);

        var polled = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrMerged, cursor: "2026-11-08T09:00:00Z", Token);

        Assert.True(polled.IsSuccess);
        Assert.Empty(polled.Value.Events);
        var nextMap = ParseCursorMap(polled.Value.NextCursor);
        Assert.Equal("2026-11-08T10:05:00Z", nextMap[RepoA]);
    }

    [Fact]
    public async Task All_repos_rate_limited_returns_rate_limited_with_original_cursor()
    {
        using var handler = new MultiRepoGitHubHandler();
        handler.RateLimitRepo(RepoA, TimeSpan.FromSeconds(90));
        using var rig = Rig.Create(handler, RepoA, RepoB);

        var priorCursor = CursorJson((RepoA, Before), (RepoB, Before));
        var polled = await rig.Poller.Poll(rig.AccountConnection, EventKind.GitHubPrMerged, priorCursor, Token);

        Assert.True(polled.IsSuccess);
        Assert.True(polled.Value.RateLimited);
        Assert.Equal(TimeSpan.FromSeconds(90), polled.Value.RetryAfter);
        Assert.Equal(priorCursor, polled.Value.NextCursor);
        _ = Assert.Single(handler.RequestedRepos);   // stops immediately on account-wide rate limit
    }

    private static string CursorJson(params (string Repo, string Value)[] entries) =>
        GitHubMultiRepoCursor.Format(entries.ToDictionary(static e => e.Repo, static e => e.Value, StringComparer.OrdinalIgnoreCase));

    private static Dictionary<string, string> ParseCursorMap(string? cursor)
    {
        Assert.NotNull(cursor);
        using var doc = JsonDocument.Parse(cursor);
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in doc.RootElement.GetProperty("repos").EnumerateObject())
        {
            map[entry.Name] = entry.Value.GetString()!;
        }

        return map;
    }

    private sealed class Rig(GitHubEventPoller poller, Connection accountConnection, HttpClient http) : IDisposable
    {
        public GitHubEventPoller Poller { get; } = poller;

        public Connection AccountConnection { get; } = accountConnection;

        public void Dispose() => http.Dispose();

        public static Rig Create(MultiRepoGitHubHandler handler, params string[] profileRepos)
        {
            var secrets = new FakeConnectionSecrets();
            var name = ConnectionSamples.Name("github", "personal");
            _ = secrets.Store(name, new TokenSet("tok-multi", RefreshToken: null, ExpiresAt: null));
            var connection = ConnectionSamples.Oauth(name) with { Config = new Dictionary<string, string>(StringComparer.Ordinal) };
            var http = new HttpClient(handler, disposeHandler: false);
            var clock = new FakeTimeProvider(KnownInstants.Epoch);
            var profile = new StubApprovedProfile(profileRepos);
            var poller = new GitHubEventPoller(http, secrets, clock, PollLimits.DefaultPageCap, burstWindow: TimeSpan.Zero, approved: profile);
            return new Rig(poller, connection, http);
        }
    }

    private sealed class StubApprovedProfile(string[] repos) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken)
        {
            var contextJson = JsonSerializer.Serialize(new { sources = new { github = new { repos } } });
            using var doc = JsonDocument.Parse(contextJson);
            var profile = new SindriProfile(SindriProfile.CurrentSchemaVersion, "owner", Context: doc.RootElement.Clone());
            return ValueTask.FromResult(Results.Success<LoadedProfile?>(new LoadedProfile(profile, Core.Ids.ProfileHash.From(new string('a', 64)), "/tmp/profile.yaml")));
        }
    }

    private sealed class MultiRepoGitHubHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, List<string>> _events = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _openPulls = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string Repo, string Number), string> _pullDetails = [];
        private readonly Dictionary<(string Repo, string Sha), string> _checkRuns = [];
        private readonly Dictionary<string, HttpStatusCode> _failures = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, TimeSpan> _rateLimits = new(StringComparer.OrdinalIgnoreCase);

        public List<string> RequestedRepos { get; } = [];

        public void AddEvent(string repo, string json)
        {
            if (!_events.TryGetValue(repo, out var list))
            {
                list = [];
                _events[repo] = list;
            }

            list.Add(json);
        }

        public void SetOpenPulls(string repo, params string[] pulls) => _openPulls[repo] = [.. pulls];

        public void SetPull(string repo, int number, string json) => _pullDetails[(repo.ToLowerInvariant(), number.ToString(CultureInfo.InvariantCulture))] = json;

        public void SetCheckRuns(string repo, string sha, string json) => _checkRuns[(repo.ToLowerInvariant(), sha)] = json;

        public void FailRepo(string repo, HttpStatusCode status) => _failures[repo] = status;

        public void RateLimitRepo(string repo, TimeSpan retryAfter) => _rateLimits[repo] = retryAfter;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var segments = request.RequestUri!.AbsolutePath.Trim('/').Split('/');
            if (segments.Length < 4 || !string.Equals(segments[0], "repos", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            var repo = segments[1] + "/" + segments[2];
            RequestedRepos.Add(repo);

            if (_rateLimits.TryGetValue(repo, out var retryAfter))
            {
                var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(retryAfter);
                return Task.FromResult(limited);
            }

            if (_failures.TryGetValue(repo, out var status))
            {
                return Task.FromResult(new HttpResponseMessage(status));
            }

            var json = AnswerJson(repo, segments);
            return Task.FromResult(json is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }

        private string? AnswerJson(string repo, string[] segments) => segments switch
        {
            ["repos", _, _, "pulls"] => "[" + string.Join(',', _openPulls.GetValueOrDefault(repo) ?? []) + "]",
            ["repos", _, _, "pulls", var number] => _pullDetails.GetValueOrDefault((repo.ToLowerInvariant(), number)),
            ["repos", _, _, "commits", var sha, "check-runs"] => _checkRuns.GetValueOrDefault((repo.ToLowerInvariant(), sha)) ?? """{"total_count":0,"check_runs":[]}""",
            ["repos", _, _, "events"] => "[" + string.Join(',', Enumerable.Reverse(_events.GetValueOrDefault(repo) ?? [])) + "]",
            _ => null,
        };
    }
}
