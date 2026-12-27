using Aw.Forge.Core;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;
using Aw.Forge.Infrastructure.Credentials;
using Aw.Forge.Infrastructure.Git;
using Aw.Forge.Infrastructure.GitHub;
using Aw.Kernel;
using Aw.Redaction;

namespace Aw.Forge.Tests.GitHub;

/// <summary>
/// The strict observation over a scripted GitHub (issue 5222, PR 1, TP-1 to TP-7): a reading is complete only when every page
/// of every source was read, the target held still and the policy was known. Anything else is a named gap, never a pass.
/// </summary>
[Trait("Lane", "unit")]
public sealed class GitHubForgeObserveTests
{
    private const string Secret = "sekret-value-0001";

    private static readonly ForgeRef _pull = new(ForgeKind.GitHub, "github.com", "acme", "widgets", 7);

    private static GitHubForge Build(ObserveServer server) =>
        new(new GitHubApi(new HttpClient(server), new Credentials(), new ForgeHosts(["github.com"])), new Credentials(), new GitPusher(Redactor.Default), Redactor.Default);

    private static async Task<PullObservation> Observe(ObserveServer server)
    {
        var result = await Build(server).Observe(_pull, TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        return result.Value;
    }

    private static ObservationGap Gap(PullObservation observation, ObservationGapKind kind) =>
        Assert.Single(observation.Gaps, g => g.Kind == kind);

    [Fact]
    public async Task Only_an_approver_the_forge_says_can_write_is_marked_so()
    {
        var server = new ObserveServer { Threads = 0 };
        foreach (var (login, id) in new[] { ("writer", "1"), ("reader", "2"), ("unknown", "3") })
        {
            server.Reviews.Add($$$"""{"id":{{{id}}},"state":"APPROVED","commit_id":"abc","body":"","user":{"login":"{{{login}}}","id":{{{id}}},"type":"User"}}""");
        }

        server.Permissions["writer"] = "write";
        server.Permissions["reader"] = "read";

        var observation = await Observe(server);

        Assert.Equal([true, false, false], observation.Reviews.Select(static r => r.CanWrite));
    }

    [Theory]
    [InlineData("cancelled", "success", 5, true)]
    [InlineData("success", "cancelled", 5, false)]
    [InlineData("cancelled", null, 5, false)]
    [InlineData("cancelled", "success", 6, false)]
    public async Task A_run_is_replaced_only_by_a_newer_deciding_run_of_its_workflow(string older, string? newer, int newerWorkflow, bool replaced)
    {
        var server = new ObserveServer
        {
            Threads = 0,
            Workflows = Inv.S($$$"""{"workflow_runs":[{"check_suite_id":10,"workflow_id":5,"event":"pull_request"},{"check_suite_id":20,"workflow_id":{{{newerWorkflow}}},"event":"pull_request"}]}"""),
        };
        server.CheckRuns.Clear();
        server.CheckRuns.Add(SuiteRun(1, 10, older));
        if (newer is not null)
        {
            server.CheckRuns.Add(SuiteRun(2, 20, newer));
        }

        var observation = await Observe(server);

        Assert.Equal(replaced, observation.Checks.Single(c => c.Conclusion == older).Replaced);
        Assert.Equal(replaced ? 1 : 0, observation.Checks.Count(static c => c.Replaced));
    }

    private static string SuiteRun(int id, int suite, string conclusion) =>
        Inv.S($$$"""{"id":{{{id}}},"name":"build","status":"completed","conclusion":"{{{conclusion}}}","head_sha":"{{{ObserveServer.Head}}}","app":{"id":1,"slug":"github-actions"},"check_suite":{"id":{{{suite}}}},"completed_at":"2026-12-01T10:00:00Z"}""");

    // TP-1
    [Fact]
    public async Task ThreadBeyondFirstPage_reads_every_page_and_finds_the_unresolved_thread_at_130()
    {
        var server = new ObserveServer { Threads = 150 };
        _ = server.Unresolved.Add(129);

        var observation = await Observe(server);

        Assert.True(observation.Complete, string.Join("; ", observation.Gaps));
        Assert.Equal(150, observation.Threads.Count);
        Assert.Equal(150, observation.Counts.ThreadTotal);
        var open = Assert.Single(observation.Threads, t => !t.Resolved);
        Assert.Equal(1129, open.RootId);
        Assert.Equal(ObserveServer.RepoId, observation.Target.RepoId);
        Assert.Equal(ObserveServer.MergeBase, observation.Target.MergeBase);
        Assert.Equal(0, server.Writes);
    }

    // TP-2
    [Fact]
    public async Task ValidEmpty_is_a_complete_reading_with_nothing_in_it()
    {
        var server = new ObserveServer { Threads = 0 };

        var observation = await Observe(server);

        Assert.True(observation.Complete, string.Join("; ", observation.Gaps));
        Assert.Empty(observation.Threads);
        Assert.Equal(0, observation.Counts.ThreadTotal);
    }

    // TP-2
    [Theory]
    [InlineData("pulls/7/reviews", ObserveFault.BadGateway, ObservationGapKind.Unavailable)]
    [InlineData("issues/7/comments", ObserveFault.Malformed, ObservationGapKind.MalformedList)]
    [InlineData("pulls/7/comments", ObserveFault.RepeatLink, ObservationGapKind.RepeatedCursor)]
    [InlineData("pulls/7/reviews", ObserveFault.Forbidden, ObservationGapKind.Refused)]
    public async Task Incomplete_lists_are_named_gaps_never_a_pass(string list, ObserveFault fault, ObservationGapKind kind)
    {
        var server = new ObserveServer { Threads = 3 };
        server.Faults[list] = (1, fault);

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Equal(kind, Gap(observation, kind).Kind);
    }

    // TP-2
    [Theory]
    [InlineData(ObserveFault.PartialGraphQl, ObservationGapKind.PartialGraphQl)]
    [InlineData(ObserveFault.RepeatLink, ObservationGapKind.RepeatedCursor)]
    [InlineData(ObserveFault.BadGateway, ObservationGapKind.Unavailable)]
    public async Task An_incomplete_thread_connection_is_a_named_gap(ObserveFault fault, ObservationGapKind kind)
    {
        var server = new ObserveServer { Threads = 150, ThreadFault = (2, fault) };

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Equal("threads", Gap(observation, kind).Source);
    }

    // TP-2
    [Fact]
    public async Task The_page_limit_with_pages_left_is_a_truncation_gap()
    {
        var server = new ObserveServer { Threads = 1, FillerPages = 200 };

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Equal("inline-comments", Gap(observation, ObservationGapKind.PageLimit).Source);
    }

    // TP-3
    [Fact]
    public async Task ForeignContinuation_is_refused_and_the_other_host_sees_no_request()
    {
        var server = new ObserveServer { Threads = 3 };
        server.Faults["pulls/7/comments"] = (1, ObserveFault.ForeignLink);

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        _ = Gap(observation, ObservationGapKind.ForeignContinuation);
        Assert.DoesNotContain(server.Seen, s => s.Url.Host == "evil.example");
        Assert.All(server.Seen, s => Assert.Equal("api.github.com", s.Url.Host));
    }

    // TP-4
    [Fact]
    public async Task MovingTarget_head_only_is_stale_with_zero_writes()
    {
        var moved = new string('d', 40);
        var server = new ObserveServer { Threads = 3, HeadAt = n => n == 0 ? ObserveServer.Head : moved };

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Contains(moved, Gap(observation, ObservationGapKind.TargetMoved).Detail, StringComparison.Ordinal);
        Assert.Equal(ObserveServer.Head, observation.Target.Head);
        Assert.Equal(0, server.Writes);
    }

    // TP-4
    [Fact]
    public async Task MovingTarget_base_only_is_stale_with_zero_writes()
    {
        var moved = new string('e', 40);
        var server = new ObserveServer { Threads = 3, BaseAt = n => n == 0 ? ObserveServer.BaseTip : moved };

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Contains(moved, Gap(observation, ObservationGapKind.TargetMoved).Detail, StringComparison.Ordinal);
        Assert.Equal(0, server.Writes);
    }

    // TP-5
    [Fact]
    public async Task RequiredContextIdentity_tells_an_empty_requirement_set_from_a_missing_context()
    {
        var none = new ObserveServer { Protection = null };
        none.CheckRuns.Clear();
        var missing = new ObserveServer();
        missing.CheckRuns.Clear();

        var empty = await Observe(none);
        var unmet = await Observe(missing);

        Assert.True(empty.Complete);
        Assert.True(empty.Required.Known);
        Assert.Empty(empty.Required.Contexts);
        Assert.Empty(empty.Required.Unmatched(empty.Checks));
        Assert.True(unmet.Required.Known);
        Assert.Equal("build", Assert.Single(unmet.Required.Unmatched(unmet.Checks)).Context);
    }

    // TP-5
    [Fact]
    public async Task RequiredContextIdentity_rejects_a_check_from_the_wrong_app_with_the_same_name()
    {
        var server = new ObserveServer();
        server.CheckRuns.Clear();
        server.CheckRuns.Add(ObserveServer.Run("build", appId: 999, "success"));

        var observation = await Observe(server);

        var required = Assert.Single(observation.Required.Contexts);
        Assert.Equal(ObserveServer.BuildApp, required.AppId);
        Assert.Equal(999, Assert.Single(observation.Checks).AppId);
        Assert.Equal("build", Assert.Single(observation.Required.Unmatched(observation.Checks)).Context);
    }

    // TP-5
    [Fact]
    public async Task A_policy_that_cannot_be_read_is_unknown_not_empty()
    {
        var server = new ObserveServer();
        server.Faults["rules/branches/main"] = (1, ObserveFault.Forbidden);

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.False(observation.Required.Known);
        _ = Gap(observation, ObservationGapKind.PolicyUnknown);
    }

    // TP-5
    [Fact]
    public async Task Ruleset_required_checks_keep_their_app_binding()
    {
        var server = new ObserveServer
        {
            Protection = null,
            Rules = "[{\"type\":\"required_status_checks\",\"parameters\":{\"required_status_checks\":[{\"context\":\"lint\",\"integration_id\":77}]}}]",
        };

        var observation = await Observe(server);

        var required = Assert.Single(observation.Required.Contexts);
        Assert.Equal(("lint", 77L, "ruleset"), (required.Context, required.AppId, required.Source));
    }

    // TP-6
    [Fact]
    public async Task TrustedReviewIdentity_keeps_the_fields_that_tell_a_real_app_from_a_lookalike()
    {
        var server = new ObserveServer();
        var head = ObserveServer.Head;
        server.Reviews.Add($"{{\"id\":1,\"state\":\"COMMENTED\",\"commit_id\":\"{head}\",\"body\":\"clean\",\"submitted_at\":\"2026-12-01T10:00:00Z\",\"user\":{{\"id\":900,\"login\":\"checker[bot]\",\"type\":\"Bot\"}}}}");
        server.Reviews.Add($"{{\"id\":2,\"state\":\"COMMENTED\",\"commit_id\":\"{head}\",\"body\":\"clean\",\"submitted_at\":\"2026-12-01T10:01:00Z\",\"user\":{{\"id\":5,\"login\":\"checker-bot\",\"type\":\"User\"}}}}");
        server.Reviews.Add($"{{\"id\":3,\"state\":\"DISMISSED\",\"commit_id\":\"{head}\",\"body\":\"clean\",\"submitted_at\":\"2026-12-01T10:02:00Z\",\"user\":{{\"id\":900,\"login\":\"checker[bot]\",\"type\":\"Bot\"}}}}");
        server.Reviews.Add("{\"id\":4,\"state\":\"COMMENTED\",\"body\":\"clean\",\"submitted_at\":\"2026-12-01T10:03:00Z\",\"user\":null}");
        server.Comments.Add("{\"id\":5,\"body\":\"clean\",\"created_at\":\"2026-12-01T10:04:00Z\",\"updated_at\":\"2026-12-01T11:00:00Z\",\"user\":{\"id\":900,\"login\":\"checker[bot]\",\"type\":\"Bot\"},\"performed_via_github_app\":{\"id\":321,\"slug\":\"checker\"}}");

        var observation = await Observe(server);

        Assert.True(observation.Complete, string.Join("; ", observation.Gaps));
        var reviews = observation.Reviews.ToDictionary(r => r.Id);
        Assert.Equal((900L, ActorKind.Bot, head), (reviews[1].Author.Id, reviews[1].Author.Kind, reviews[1].Commit));
        Assert.Equal((5L, ActorKind.User), (reviews[2].Author.Id, reviews[2].Author.Kind));
        Assert.Equal("DISMISSED", reviews[3].State);
        Assert.Equal((0L, ActorKind.Missing), (reviews[4].Author.Id, reviews[4].Author.Kind));
        Assert.Null(reviews[4].Commit);
        var comment = Assert.Single(observation.Comments);
        _ = Assert.NotNull(comment.EditedAt);
        Assert.Equal(321, comment.Author.AppId);
        Assert.Equal(64, reviews[1].BodyDigest.Length);
        Assert.Equal(reviews[1].BodyDigest, reviews[2].BodyDigest, StringComparer.Ordinal);
    }

    // TP-7
    [Fact]
    public async Task BoundedReplay_a_throttled_second_page_exposes_the_retry_time_and_is_not_complete()
    {
        var server = new ObserveServer { Threads = 150, ThreadFault = (2, ObserveFault.Throttle) };

        var throttled = await Observe(server);
        server.ThreadFault = null;
        var replay = await Observe(server);

        Assert.False(throttled.Complete);
        _ = Gap(throttled, ObservationGapKind.RateLimited);
        Assert.Equal(TimeSpan.FromSeconds(42), throttled.RetryAfter);
        Assert.True(replay.Complete, string.Join("; ", replay.Gaps));
        Assert.Equal(150, replay.Threads.Count);
    }

    // TP-7
    [Fact]
    public async Task A_cancelled_reading_returns_no_result()
    {
        var server = new ObserveServer { Threads = 150 };
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Build(server).Observe(_pull, cancel.Token));
    }

    [Fact]
    public async Task Identical_state_gives_the_same_digest_and_a_new_review_changes_it()
    {
        var server = new ObserveServer { Threads = 3 };

        var first = await Observe(server);
        var second = await Observe(server);
        server.Reviews.Add("{\"id\":9,\"state\":\"COMMENTED\",\"body\":\"x\",\"user\":{\"id\":5,\"login\":\"dev\",\"type\":\"User\"}}");
        var third = await Observe(server);

        Assert.Equal(first.Digest, second.Digest, StringComparer.Ordinal);
        Assert.NotEqual(first.Digest, third.Digest, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_host_outside_the_list_sends_nothing()
    {
        var server = new ObserveServer();

        var result = await Build(server).Observe(_pull with { Host = "evil.example" }, TestContext.Current.CancellationToken);

        Assert.Equal(ForgeErrors.HostNotAllowed.Code, result.Error.Code);
        Assert.Empty(server.Seen);
    }

    [Fact]
    public async Task The_credential_goes_only_to_the_api_host()
    {
        var server = new ObserveServer { Threads = 3 };

        _ = await Observe(server);

        Assert.All(server.Seen, s => Assert.Equal("Bearer " + Secret, s.Authorization));
        Assert.All(server.Seen, s => Assert.Equal("api.github.com", s.Url.Host));
    }

    // review of #5321: a 404 means "no statuses" on the first page only
    [Fact]
    public async Task A_404_after_the_first_statuses_page_is_a_gap_not_the_end()
    {
        var server = new ObserveServer();
        server.Statuses.AddRange(Enumerable.Range(0, 150).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{{\"id\":{i + 1},\"context\":\"ctx{i}\",\"state\":\"success\",\"updated_at\":\"2026-12-01T10:00:00Z\"}}")));
        server.Faults["statuses"] = (2, ObserveFault.NotFound);

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Contains(observation.Gaps, g => g.Source == "statuses");
    }

    [Fact]
    public async Task A_404_on_the_first_statuses_page_means_no_statuses()
    {
        var server = new ObserveServer();
        server.Faults["statuses"] = (1, ObserveFault.NotFound);

        var observation = await Observe(server);

        Assert.True(observation.Complete, string.Join("; ", observation.Gaps));
    }

    // review of #5321: a re-read that can't say where the head is must not pass as "unmoved"
    [Fact]
    public async Task A_target_reread_without_a_head_is_a_gap()
    {
        var server = new ObserveServer { HeadlessReread = true };

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Contains(observation.Gaps, g => g.Source == "target" && g.Kind == ObservationGapKind.TargetMoved);
    }

    // review of #5321: a next link on the API host but into another repository is not this list
    [Fact]
    public async Task A_next_link_into_another_path_is_not_followed()
    {
        var server = new ObserveServer { Threads = 3 };
        server.Faults["pulls/7/comments"] = (1, ObserveFault.OtherPath);

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        _ = Gap(observation, ObservationGapKind.ForeignContinuation);
        Assert.DoesNotContain(server.Seen, s => s.Url.AbsolutePath.Contains("/other/", StringComparison.Ordinal));
    }

    // review of #5321: GitHub's next links use /repositories/<id>/; only the id read from the pull is accepted
    [Fact]
    public async Task A_next_link_naming_another_repository_id_is_not_followed()
    {
        var server = new ObserveServer { Threads = 3 };
        server.Faults["pulls/7/comments"] = (1, ObserveFault.OtherRepoId);

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        _ = Gap(observation, ObservationGapKind.ForeignContinuation);
        Assert.DoesNotContain(server.Seen, s => s.Url.AbsolutePath.Contains("/repositories/999/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Id_form_next_links_are_followed_on_every_list()
    {
        var server = new ObserveServer { Threads = 250 };

        var observation = await Observe(server);

        Assert.True(observation.Complete, string.Join("; ", observation.Gaps));
        Assert.Equal(250, observation.Counts.InlineComments);
        Assert.Contains(server.Seen, s => s.Url.AbsolutePath.StartsWith("/repositories/4242/pulls/7/comments", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_thread_cursor_page_limit_is_a_truncation_gap()
    {
        var server = new ObserveServer { Threads = (GitHubObservation.PageLimit * ObserveServer.PageSize) + 1 };

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Contains(observation.Gaps, g => g.Kind == ObservationGapKind.PageLimit && g.Source == "threads");
    }

    [Fact]
    public async Task The_check_runs_page_limit_is_a_truncation_gap()
    {
        var server = new ObserveServer();
        server.CheckRuns.AddRange(Enumerable.Range(0, GitHubObservation.PageLimit * ObserveServer.PageSize).Select(i => ObserveServer.Run("c" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), ObserveServer.BuildApp, "success")));

        var observation = await Observe(server);

        Assert.False(observation.Complete);
        Assert.Contains(observation.Gaps, g => g.Kind == ObservationGapKind.PageLimit && g.Source == "check-runs");
    }

    private sealed class Credentials : ICredentialSource
    {
        public ValueTask<Result<string>> Token(string host, bool refresh, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success(Secret));
    }
}
