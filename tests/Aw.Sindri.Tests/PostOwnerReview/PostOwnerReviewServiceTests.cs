using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.PostOwnerReview;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.PostOwnerReview;

/// <summary>Posting a review as the owner (PR review page spec §8.3): one review through the owner's client, once per id, never by a session, never an approval of the owner's own PR.</summary>
[Lane(TestLane.Unit)]
public sealed class PostOwnerReviewServiceTests
{
    private const string Owner = "joi-example";
    private static readonly string _head = new('a', 40);
    private readonly SliceHarness _h = new();
    private readonly FakePullRequests _forge = new(["github.com"]) { SelfLogin = Owner };
    private readonly FakePull _pull;
    private readonly PostOwnerReviewService _service;

    public PostOwnerReviewServiceTests()
    {
        _pull = _forge.Add(new PullRepo("github.com", "acme", "api"), 1, "feat/retry", _head);
        _pull.Author = "someone-else";
        var pr = new ReviewPull("acme/api", 1, "Add retry budget", "someone-else", Draft: false, new DateTimeOffset(2025, 12, 29, 12, 0, 0, TimeSpan.Zero), new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero), _head, [], [], ReviewersRead: true, [], Url: _pull.Link);
        var facts = new FakeReviewFacts().With(new ReviewFactsSnapshot([pr], Github: null, new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, [])));
        _service = new PostOwnerReviewService(_h.Callers, facts, new OwnerOver(_forge));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<Result<PostOwnerReviewResponse>> Post(string verdict = "approve", string body = "", string id = "r1", string? head = null, CallerClass caller = CallerClass.Human)
    {
        using var scope = _h.Callers.Enter(new CallerContext(caller, Terminal: false, "test", _h.Ids.New<CommandId>(), _h.Ids.New<CorrelationId>(), Repo: null));
        return await _service.Handle(new PostOwnerReviewRequest("acme", "api", 1, head ?? _head, verdict, body, id), Token);
    }

    [Fact]
    public async Task Approve_posts_one_review_with_the_owner_marker_on_the_head_read()
    {
        var posted = await Post("approve", "Looks good.");

        Assert.True(posted.IsSuccess, "approve should post (Part of #3099)");
        Assert.Equal("posted", posted.Value.Outcome);
        var review = Assert.Single(_pull.Reviews.Values);
        Assert.Equal((PullReviewVerdict.Approve, "owner-review:r1", _head, "Looks good."), (review.Verdict, review.Marker, review.ExpectedHead, review.Body));
    }

    [Fact]
    public async Task Request_changes_posts_the_verdict_and_needs_a_body()
    {
        var empty = await Post("request-changes", body: "  ");
        var posted = await Post("request-changes", "Guard the null.", id: "r2");

        Assert.True(empty.IsError, "request-changes with no text is refused (Part of #3099)");
        Assert.Equal(PullReviewVerdict.RequestChanges, Assert.Single(_pull.Reviews.Values).Verdict);
        Assert.True(posted.IsSuccess, "request-changes with text posts (Part of #3099)");
    }

    [Fact]
    public async Task A_retry_with_the_same_id_posts_nothing_more()
    {
        _ = await Post(id: "same");
        var again = await Post(id: "same");

        Assert.Equal("alreadyDelivered", again.Value.Outcome);
        _ = Assert.Single(_pull.Reviews);
    }

    [Fact]
    public async Task A_session_is_refused_and_nothing_is_posted()
    {
        var refused = await Post(caller: CallerClass.Session);

        Assert.Equal("SND-AUTH-002", refused.Error.Code);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task A_moved_head_is_SND_REVIEW_011()
    {
        var moved = await Post(head: new string('b', 40));

        Assert.Equal("SND-REVIEW-011", moved.Error.Code);
        Assert.Empty(_pull.Reviews);
    }

    [Fact]
    public async Task Approving_your_own_PR_is_refused()
    {
        _pull.Author = Owner;

        var approve = await Post("approve");

        Assert.Equal("SND-CLI-003", approve.Error.Code);
        Assert.Empty(_pull.Reviews);
    }

    /// <summary>The owner's port over the fake forge.</summary>
    private sealed class OwnerOver(FakePullRequests forge) : IOwnerReviews
    {
        public ValueTask<Result<string>> Self(CancellationToken cancellationToken) => forge.Self(cancellationToken);

        public ValueTask<Result<PullView>> Get(string link, CancellationToken cancellationToken) => forge.Get(link, cancellationToken);

        public ValueTask<Result<PullReviewOutcome>> SubmitReview(PullReview review, CancellationToken cancellationToken) => forge.SubmitReview(review, cancellationToken);
    }
}
