using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Connections;

/// <summary>
/// The GitHub kinds the events feed can't carry (#3201, #2988): github.pr.checks and github.pr.conflict come from the open pull requests' state
/// (GET /repos/{r}/pulls, then /commits/{head}/check-runs or /pulls/{n}), compared with the state the cursor holds. The first poll is a baseline;
/// a change fires once, and the same state on the next poll fires nothing. The new feed kinds (github.pr.updated ...) poll through the feed.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class GitHubPullStatePollTests
{
    private const string Repo = "acme/app";
    private const string Before = "2026-11-08T09:00:00Z";

    private static readonly EventKind _checks = new("github.pr.checks");
    private static readonly EventKind _conflict = new("github.pr.conflict");
    private static readonly EventKind _updated = new("github.pr.updated");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Checks_take_a_baseline_then_a_red_on_the_same_head_fires_once_with_the_failing_names()
    {
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "completed", "success", "2026-11-08T10:01:00Z"), ("lint", "in_progress", null, null)));
        using var h = PollerHarness.For("github", provider);

        var baseline = await h.Poller.Poll(h.Connection, _checks, cursor: null, Token);
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "completed", "success", "2026-11-08T10:01:00Z"), ("lint", "completed", "failure", "2026-11-08T10:02:00Z")));
        var red = await h.Poller.Poll(h.Connection, _checks, baseline.Value.NextCursor, Token);
        var again = await h.Poller.Poll(h.Connection, _checks, red.Value.NextCursor, Token);

        Assert.True(baseline.IsSuccess);
        Assert.Empty(baseline.Value.Events);
        Assert.NotNull(baseline.Value.NextCursor);
        var fired = Assert.Single(red.Value.Events);
        Assert.Equal(_checks, fired.Kind);
        Assert.Equal("red", fired.Fields["conclusion"]);
        Assert.Equal("[\"lint\"]", fired.Fields["failing"]);
        Assert.Equal("42", fired.Fields["number"]);
        Assert.Equal("github:acme/app#42:checks:abc123:red:7002", fired.DeliveryKey);
        Assert.Equal(DateTimeOffset.Parse("2026-11-08T10:02:00Z", System.Globalization.CultureInfo.InvariantCulture), fired.OccurredAt);   // the last check that finished
        Assert.Empty(again.Value.Events);   // still red on the same head: nothing new
    }

    [Fact]
    public async Task Checks_that_finish_green_fire_green_with_no_failing_names()
    {
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "queued", null, null)));
        using var h = PollerHarness.For("github", provider);

        var baseline = await h.Poller.Poll(h.Connection, _checks, cursor: null, Token);
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "completed", "success", "2026-11-08T10:05:00Z"), ("docs", "completed", "skipped", "2026-11-08T10:04:00Z")));
        var green = await h.Poller.Poll(h.Connection, _checks, baseline.Value.NextCursor, Token);

        var fired = Assert.Single(green.Value.Events);
        Assert.Equal("green", fired.Fields["conclusion"]);
        Assert.Equal("[]", fired.Fields["failing"]);
    }

    [Theory]
    [InlineData(42, true, "green", "[]")]
    [InlineData(43, false, "green", "[]")]
    [InlineData(43, true, "red", "[\"PR description\"]")]
    [InlineData(null, true, "red", "[\"PR description\"]")]
    public async Task Only_a_rerun_in_the_same_suite_can_replace_a_timeout(int? newerSuite, bool timeout, string conclusion, string failing)
    {
        var provider = new FakeProvider();
        provider.SetGitHubAnnotations(7001, timeout ? "The job has exceeded the maximum execution time of 45m0s" : "Canceling since a higher priority waiting request for pr-description-5569 exists");
        var suite = newerSuite?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null";
        var checks = $$$"""
            {"check_runs":[
              {"id":7001,"app":{"id":15368},"check_suite":{"id":42},"name":"PR description","status":"completed","conclusion":"cancelled"},
              {"id":7002,"app":{"id":15368},"check_suite":{"id":{{{suite}}}},"name":"PR description","status":"completed","conclusion":"success"},
              {"id":7003,"name":"build","status":"completed","conclusion":"success"}
            ]}
            """;

        var fired = Assert.Single(await AfterBaseline(provider, checks));

        Assert.Equal(conclusion, fired.Fields["conclusion"]);
        Assert.Equal(failing, fired.Fields["failing"]);
    }

    [Fact]
    public async Task A_red_check_beside_a_replaced_cancelled_run_is_red_and_only_the_red_check_is_named()
    {
        var fired = Assert.Single(await AfterBaseline(("lint", "completed", "cancelled", "2026-11-08T10:01:00Z"), ("lint", "completed", "success", "2026-11-08T10:02:00Z"), ("build", "completed", "failure", "2026-11-08T10:05:00Z")));

        Assert.Equal("red", fired.Fields["conclusion"]);
        Assert.Equal("[\"build\"]", fired.Fields["failing"]);
    }

    [Fact]
    public async Task A_failure_still_counts_when_another_workflow_has_a_passing_check_of_the_same_name()
    {
        // why: two workflows of this repo both have a 'PR description' job, so a newer run of a name does not prove that it replaced the older one
        var fired = Assert.Single(await AfterBaseline(("PR description", "completed", "failure", "2026-11-08T10:01:00Z"), ("PR description", "completed", "success", "2026-11-08T10:02:00Z")));

        Assert.Equal("red", fired.Fields["conclusion"]);
    }

    [Fact]
    public async Task A_cancelled_run_that_nothing_replaced_is_neither_red_nor_green()
    {
        Assert.Empty(await AfterBaseline(("lint", "completed", "success", "2026-11-08T10:01:00Z"), ("build", "completed", "cancelled", "2026-11-08T10:05:00Z")));
    }

    [Fact]
    public async Task A_job_that_ran_past_its_time_limit_is_red_although_GitHub_calls_it_cancelled()
    {
        var provider = new FakeProvider();
        provider.SetGitHubAnnotations(7002, "The job has exceeded the maximum execution time of 45m0s", "The operation was canceled.");

        var fired = Assert.Single(await AfterBaseline(provider, ("lint", "completed", "success", "2026-11-08T10:01:00Z"), ("build", "completed", "cancelled", "2026-11-08T10:05:00Z")));

        Assert.Equal("red", fired.Fields["conclusion"]);
        Assert.Equal("[\"build\"]", fired.Fields["failing"]);
    }

    [Fact]
    public async Task A_job_somebody_cancelled_is_not_red_and_its_annotations_are_read_once()
    {
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2020-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "completed", "cancelled", "2020-11-08T10:05:00Z")));
        provider.SetGitHubAnnotations(7001, "The operation was canceled.");
        using var h = PollerHarness.For("github", provider);

        var first = await h.Poller.Poll(h.Connection, _checks, cursor: null, Token);
        var second = await h.Poller.Poll(h.Connection, _checks, first.Value.NextCursor, Token);

        Assert.Empty(second.Value.Events);
        _ = Assert.Single(provider.Requests, static r => r.Uri.AbsolutePath.EndsWith("/annotations", StringComparison.Ordinal));
    }

    // What the second poll fires when the checks were still running at the first one.
    private static Task<IReadOnlyList<PolledEvent>> AfterBaseline(params (string Name, string Status, string? Conclusion, string? CompletedAt)[] runs) => AfterBaseline(new FakeProvider(), runs);

    private static Task<IReadOnlyList<PolledEvent>> AfterBaseline(FakeProvider provider, params (string Name, string Status, string? Conclusion, string? CompletedAt)[] runs) =>
        AfterBaseline(provider, GitHubFeedFixtures.CheckRuns(runs));

    private static async Task<IReadOnlyList<PolledEvent>> AfterBaseline(FakeProvider provider, string checks)
    {
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "in_progress", null, null)));
        using var h = PollerHarness.For("github", provider);

        var baseline = await h.Poller.Poll(h.Connection, _checks, cursor: null, Token);
        provider.SetGitHubCheckRuns("abc123", checks);
        return (await h.Poller.Poll(h.Connection, _checks, baseline.Value.NextCursor, Token)).Value.Events;
    }

    [Fact]
    public async Task A_new_head_that_goes_red_again_fires_again_under_its_own_delivery_id()
    {
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("lint", "completed", "failure", "2026-11-08T10:02:00Z")));
        using var h = PollerHarness.For("github", provider);

        var baseline = await h.Poller.Poll(h.Connection, _checks, cursor: null, Token);
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "def456", "2026-11-08T10:10:00Z"));
        provider.SetGitHubCheckRuns("def456", GitHubFeedFixtures.CheckRuns(("lint", "completed", "failure", "2026-11-08T10:12:00Z")));
        var red = await h.Poller.Poll(h.Connection, _checks, baseline.Value.NextCursor, Token);

        Assert.Equal("github:acme/app#42:checks:def456:red:7001", Assert.Single(red.Value.Events).DeliveryKey);
    }

    [Fact]
    public async Task A_pull_request_that_goes_dirty_fires_one_conflict()
    {
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubPull(42, GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z", mergeableState: "clean"));
        using var h = PollerHarness.For("github", provider);

        var baseline = await h.Poller.Poll(h.Connection, _conflict, cursor: null, Token);
        provider.SetGitHubPull(42, GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:20:00Z", mergeableState: "dirty"));
        var dirty = await h.Poller.Poll(h.Connection, _conflict, baseline.Value.NextCursor, Token);
        var again = await h.Poller.Poll(h.Connection, _conflict, dirty.Value.NextCursor, Token);

        Assert.Empty(baseline.Value.Events);
        var fired = Assert.Single(dirty.Value.Events);
        Assert.Equal(_conflict, fired.Kind);
        Assert.Equal("github:acme/app#42:conflict:abc123:1", fired.DeliveryKey);
        Assert.Equal("main", fired.Fields["baseRef"]);
        Assert.Empty(again.Value.Events);
    }

    [Fact]
    public async Task A_mergeable_state_GitHub_has_not_worked_out_yet_fires_nothing_and_keeps_the_last_state()
    {
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubPull(42, GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:00:00Z", mergeableState: "clean"));
        using var h = PollerHarness.For("github", provider);

        var baseline = await h.Poller.Poll(h.Connection, _conflict, cursor: null, Token);
        provider.SetGitHubPull(42, GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:20:00Z", mergeableState: "unknown"));
        var unknown = await h.Poller.Poll(h.Connection, _conflict, baseline.Value.NextCursor, Token);
        provider.SetGitHubPull(42, GitHubFeedFixtures.OpenPull(Repo, 42, "abc123", "2026-11-08T10:21:00Z", mergeableState: "dirty"));
        var dirty = await h.Poller.Poll(h.Connection, _conflict, unknown.Value.NextCursor, Token);

        Assert.Empty(unknown.Value.Events);
        _ = Assert.Single(dirty.Value.Events);
    }

    [Fact]
    public async Task A_new_feed_kind_polls_through_the_events_feed()
    {
        var provider = new FakeProvider();
        provider.AddGitHubEvent(GitHubFeedFixtures.PullRequest("5001", Repo, 42, "synchronize", "2026-11-08T10:00:00Z", headSha: "def456"));
        provider.AddGitHubEvent(GitHubFeedFixtures.PullRequest("5002", Repo, 43, "opened", "2026-11-08T10:01:00Z"));
        using var h = PollerHarness.For("github", provider);

        var polled = await h.Poller.Poll(h.Connection, _updated, Before, Token);

        var e = Assert.Single(polled.Value.Events);
        Assert.Equal("github:5001", e.DeliveryKey);
        Assert.Equal("def456", e.Fields["headSha"]);
    }

    [Fact]
    public async Task A_trimmed_event_gets_title_author_and_draft_from_one_pull_request_read()
    {
        var provider = new FakeProvider();
        provider.AddGitHubEvent(ProviderFixtures.GitHubPrTrimmed("6001", Repo, 77, "opened", "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubPull(77, GitHubFeedFixtures.OpenPull(Repo, 77, "abc123", "2026-11-08T10:00:00Z", mergeableState: "clean", draft: true));
        using var h = PollerHarness.For("github", provider);

        var polled = await h.Poller.Poll(h.Connection, EventKind.GitHubPrOpened, Before, Token);

        var e = Assert.Single(polled.Value.Events);
        Assert.Equal(GitHubFeedFixtures.Title, e.Fields["title"]);
        Assert.Equal(GitHubFeedFixtures.Author, e.Fields["author"]);
        Assert.Equal("true", e.Fields["draft"]);
    }
}
