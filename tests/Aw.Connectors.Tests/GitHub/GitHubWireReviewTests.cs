using System.Text.Json;
using Aw.Connectors.Infrastructure.GitHub;

namespace Aw.Connectors.Tests.GitHub;

/// <summary>PR review page spec §5.6: the single-pull-request reply's reviewers and head, and the review list reduced to each reviewer's latest review.</summary>
public sealed class GitHubWireReviewTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static JsonElement Review(string login, string state, string? commit, string submittedAt) =>
        Json($$"""{"user":{"login":"{{login}}"},"state":"{{state}}","commit_id":{{(commit is null ? "null" : $"\"{commit}\"")}},"submitted_at":"{{submittedAt}}"}""");

    [Fact, Trait("Lane", "unit")]
    public void A_pull_request_with_two_requested_reviewers_keeps_both_logins_and_the_head()
    {
        var detail = GitHubWire.ReadPull(Json("""{"merged":false,"requested_reviewers":[{"login":"bob"},{"login":"cy"}],"head":{"sha":"abc123"}}"""), []);

        Assert.Equal(["bob", "cy"], detail.RequestedReviewers);
        Assert.Equal("abc123", detail.HeadSha);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_pull_request_with_no_requested_reviewers_and_no_head_reads_as_none()
    {
        var detail = GitHubWire.ReadPull(Json("""{"merged":false}"""), []);

        Assert.Empty(detail.RequestedReviewers ?? []);
        Assert.Null(detail.HeadSha);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_pull_requests_comment_count_adds_its_review_comments_to_its_conversation_comments()
    {
        var detail = GitHubWire.ReadPull(Json("""{"id":9,"number":4,"created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-02T00:00:00Z","comments":2,"review_comments":3,"labels":[{"name":"bug"},{"name":"api"}]}"""), []);

        Assert.Equal((2, 3, "bug,api"), (detail.Entry!.Comments, detail.ReviewComments, string.Join(',', detail.Entry.Labels)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_pull_request_reply_without_review_comments_keeps_the_conversation_count()
    {
        var detail = GitHubWire.ReadPull(Json("""{"id":9,"number":4,"created_at":"2026-01-01T00:00:00Z","updated_at":"2026-01-02T00:00:00Z","comments":2}"""), []);

        Assert.Equal((2, 0), (detail.Entry!.Comments, detail.ReviewComments));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_request_to_a_team_alone_gives_no_reviewer_logins()
    {
        var detail = GitHubWire.ReadPull(Json("""{"requested_reviewers":[],"requested_teams":[{"slug":"core","name":"Core"}],"head":{"sha":"abc123"}}"""), []);

        Assert.Empty(detail.RequestedReviewers ?? []);
    }

    [Fact, Trait("Lane", "unit")]
    public void Each_logins_latest_review_by_submitted_at_wins_whatever_the_order()
    {
        var latest = GitHubWire.LatestReviews(
        [
            Review("bob", "COMMENTED", "c3", "2026-11-02T10:00:00Z"),
            Review("bob", "APPROVED", "c1", "2026-11-01T10:00:00Z"),
            Review("ada", "APPROVED", "c2", "2026-11-01T11:00:00Z"),
        ]);

        Assert.Equal([("ada", "c2"), ("bob", "c3")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_later_comment_keeps_the_reviewers_change_request_and_moves_the_reviewed_commit()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "CHANGES_REQUESTED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "COMMENTED", "c2", "2026-11-01T10:05:00Z"),
        ]);

        Assert.Equal([("bob", "c2", (string?)"CHANGES_REQUESTED")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_approval_after_a_change_request_clears_it_even_with_a_comment_after()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("ada", "CHANGES_REQUESTED", "c1", "2026-11-01T10:00:00Z"),
            Review("ada", "APPROVED", "c2", "2026-11-01T11:00:00Z"),
            Review("ada", "COMMENTED", "c3", "2026-11-01T12:00:00Z"),
        ]);

        Assert.Equal([("ada", "c3", (string?)"APPROVED")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_reviewer_who_only_commented_keeps_commented()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("cy", "COMMENTED", "c1", "2026-11-01T10:00:00Z"),
            Review("cy", "COMMENTED", "c2", "2026-11-01T11:00:00Z"),
        ]);

        Assert.Equal([("cy", "c2", (string?)"COMMENTED")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_latest_review_keeps_its_state_so_changes_requested_is_seen_until_a_later_review_replaces_it()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "CHANGES_REQUESTED", "c1", "2026-11-01T10:00:00Z"),
            Review("ada", "APPROVED", "c2", "2026-11-01T11:00:00Z"),
            Review("ada", "CHANGES_REQUESTED", "c3", "2026-11-02T11:00:00Z"),
            Review("cy", "CHANGES_REQUESTED", "c1", "2026-11-01T09:00:00Z"),
            Review("cy", "APPROVED", "c3", "2026-11-03T09:00:00Z"),
        ]);

        Assert.Equal([("ada", "c3", "CHANGES_REQUESTED"), ("bob", "c1", "CHANGES_REQUESTED"), ("cy", "c3", "APPROVED")], latest);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"merged":false,"mergeable":false}""", false)]
    [InlineData("""{"merged":false,"mergeable":true}""", true)]
    [InlineData("""{"merged":false,"mergeable":null}""", null)]
    [InlineData("""{"merged":false}""", null)]
    public void The_pull_request_reply_says_whether_it_can_merge_and_a_missing_answer_stays_unknown(string reply, bool? mergeable)
        => Assert.Equal(mergeable, GitHubWire.ReadPull(Json(reply), []).Mergeable);

    [Fact, Trait("Lane", "unit")]
    public void A_pending_review_is_skipped_so_the_one_before_it_counts()
    {
        var latest = GitHubWire.LatestReviews(
        [
            Review("bob", "APPROVED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "PENDING", "c9", "2026-11-03T10:00:00Z"),
            Review("ada", "PENDING", "c8", "2026-11-03T10:00:00Z"),
        ]);

        Assert.Equal([("bob", "c1")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dismissed_review_is_skipped_so_the_one_before_it_counts()
    {
        var latest = GitHubWire.LatestReviews(
        [
            Review("bob", "APPROVED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "DISMISSED", "c9", "2026-11-03T10:00:00Z"),
        ]);

        Assert.Equal([("bob", "c1")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dismissed_newest_change_request_leaves_no_verdict_and_the_older_change_request_does_not_come_back()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "CHANGES_REQUESTED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "DISMISSED", "c2", "2026-11-01T11:00:00Z"),
        ]);

        Assert.Equal([("bob", "c1", null)], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dismissed_change_request_after_an_approval_leaves_no_verdict_and_the_approval_does_not_come_back()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "APPROVED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "DISMISSED", "c2", "2026-11-01T11:00:00Z"),
        ]);

        Assert.Equal([("bob", "c1", null)], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_approval_after_a_dismissed_review_is_the_verdict()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "DISMISSED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "APPROVED", "c2", "2026-11-01T11:00:00Z"),
        ]);

        Assert.Equal([("bob", "c2", (string?)"APPROVED")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_dismissed_older_review_keeps_the_newer_change_request()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "DISMISSED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "CHANGES_REQUESTED", "c2", "2026-11-01T11:00:00Z"),
        ]);

        Assert.Equal([("bob", "c2", (string?)"CHANGES_REQUESTED")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_comment_after_a_dismissed_change_request_leaves_no_verdict_and_moves_the_reviewed_commit()
    {
        var latest = GitHubWire.LatestReviewStates(
        [
            Review("bob", "CHANGES_REQUESTED", "c1", "2026-11-01T10:00:00Z"),
            Review("bob", "DISMISSED", "c1", "2026-11-01T11:00:00Z"),
            Review("bob", "COMMENTED", "c2", "2026-11-01T12:00:00Z"),
        ]);

        Assert.Equal([("bob", "c2", null)], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_newer_review_wins_even_when_it_is_listed_before_the_older_one()
    {
        var latest = GitHubWire.LatestReviews(
        [
            Review("bob", "COMMENTED", "c3", "2026-11-02T10:00:00Z"),
            Review("bob", "APPROVED", "c1", "2026-11-01T10:00:00Z"),
        ]);

        Assert.Equal([("bob", "c3")], latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_review_without_a_login_or_a_commit_is_skipped()
    {
        var latest = GitHubWire.LatestReviews(
        [
            Json("""{"user":null,"state":"APPROVED","commit_id":"c1","submitted_at":"2026-11-01T10:00:00Z"}"""),
            Review("bob", "APPROVED", commit: null, "2026-11-01T10:00:00Z"),
        ]);

        Assert.Empty(latest);
    }

    [Fact, Trait("Lane", "unit")]
    public void Ahead_by_is_read_from_a_compare_reply_and_is_null_without_it()
    {
        Assert.Equal(2, GitHubWire.AheadBy(Json("""{"status":"ahead","ahead_by":2}""")));
        Assert.Null(GitHubWire.AheadBy(Json("""{"status":"diverged"}""")));
    }
}
