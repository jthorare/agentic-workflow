using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A press merges only once the review of this very head is done.</summary>
public sealed partial class MergeCardServiceTests
{
    private readonly Receipts _receipts = new();

    [Theory]
    [InlineData(null, Head, "none")]
    [InlineData("COMMENTED", Head, "none")]
    [InlineData("APPROVED", Pushed, "older")]
    public async Task The_owners_press_merges_a_head_without_a_finished_review(string? state, string commit, string said)
    {
        var pull = Green(1);
        if (state is null)
        {
            Unreviewed(1, pull);
        }
        else
        {
            Reviewed(1, pull, state, commit);
            pull.ReviewDecision = null;
        }

        var card = await Card(pull);
        var looked = await Look(card);
        var merged = await Press(Shown(card) with { Unreviewed = true });

        Assert.Equal((said, null), (looked.Value.Review, looked.Value.Blocker));
        Assert.True(merged.IsSuccess, merged.IsError ? merged.Error.Message : null);
        Assert.EndsWith("without a review", Assert.Single(await MergeLines(card)).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_press_that_saw_a_review_merges_nothing_when_there_is_none()
    {
        var pull = Green(1);
        Unreviewed(1, pull);

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-003", refused.Error.Code);
        Assert.Contains("The review is not done", refused.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CHANGES_REQUESTED")]
    [InlineData(null)]
    public async Task Changes_asked_for_after_the_question_merge_nothing(string? decision)
    {
        var pull = Green(1);
        Unreviewed(1, pull);
        var card = await Card(pull);
        var looked = await Look(card);
        Reviewed(1, pull, "CHANGES_REQUESTED", Head, canWrite: false);
        pull.ReviewDecision = decision; // why: an unprotected repository reports no decision

        var refused = await Press(Shown(card) with { Unreviewed = true });

        Assert.Equal("none", looked.Value.Review);
        Assert.Empty(_forge.Merges);
        Assert.Contains("Changes were asked for", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reviews_that_were_not_all_read_merge_nothing()
    {
        var pull = Green(1);
        _forge.Observations[Link(1)] = _forge.Observations[Link(1)] with { Complete = false, Gaps = [new ObservedPullGap("PageLimit", "reviews", "cut short")] };

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Contains("could not read every review", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reading_of_another_head_merges_nothing()
    {
        var pull = Green(1);
        var seen = _forge.Observations[Link(1)];
        _forge.Observations[Link(1)] = seen with { Target = seen.Target with { Head = Pushed } };

        var refused = await Press(Shown(await Card(pull)) with { Unreviewed = true });

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-002", refused.Error.Code);
    }

    [Theory]
    [InlineData(true, "reviewed")]
    [InlineData(false, "none")]
    public async Task A_receipt_counts_only_when_review_readiness_would_take_it(bool verified, string said)
    {
        var pull = Green(1);
        Unreviewed(1, pull);
        var files = (await _forge.Files(Link(1), Token)).Value;
        _receipts.Value = new ReviewReceipt(4242, 1, Base, Base, Head, PullDiff.Digest(files)!, "ses_reviewer", "sealed", verified);

        var looked = await Look(await Card(pull));

        Assert.Equal(said, looked.Value.Review);
    }

    [Fact]
    public async Task A_head_without_checks_says_it_has_none()
    {
        var pull = Green(1);
        pull.ChecksState = PullChecksState.None;

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Contains("This pull request has no checks", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_question_before_a_merge_names_the_review_and_the_checks()
    {
        var card = await Card(Green(1));

        var looked = await new GetCardMergeService(_rig.H.Cards(), Look(), new InMemoryProfiles()).Handle(new GetCardMergeRequest(card.Value), Token);

        Assert.Equal(("approved", "Passing", null), (looked.Value.Review, looked.Value.Checks, looked.Value.Blocker));
    }

    private async Task<Result<GetCardMergeResponse>> Look(BoardCardId card) =>
        await new GetCardMergeService(_rig.H.Cards(), Look(), new InMemoryProfiles()).Handle(new GetCardMergeRequest(card.Value), Token);

    private const string Base = "1111111111111111111111111111111111111111";

    private static string Link(int number) => string.Create(CultureInfo.InvariantCulture, $"https://github.com/acme/api/pull/{number}");

    private void Reviewed(int number, FakePull pull, string state, string commit, bool canWrite = true, bool bot = false)
    {
        pull.ReviewDecision = string.Equals(state, "COMMENTED", StringComparison.Ordinal) ? null : state;
        Observed(number, pull, [new ObservedPullReview(1, state, commit, new ObservedPullActor(7, "reviewer", bot, AppId: null), SubmittedAt: null, string.Empty, "digest", Url: null) { CanWrite = canWrite }]);
    }

    private void Unreviewed(int number, FakePull pull)
    {
        pull.ReviewDecision = null;
        Observed(number, pull, []);
    }

    private void Observed(int number, FakePull pull, IReadOnlyList<ObservedPullReview> reviews, string conclusion = "success") =>
        _forge.Observations[Link(number)] = new ObservedPull(
            new ObservedPullTarget(4242, Link(number), number, "main", Base, Base, pull.HeadSha, Open: true, Draft: false, Mergeable: true),
            Complete: true, [], [], reviews, [], [new ObservedPullCheck("build", IsStatus: false, 1, conclusion)], new ObservedPullPolicy(Known: true, []), "obs");

    private sealed class Receipts : IReviewReceipts
    {
        internal ReviewReceipt? Value { get; set; }

        public ValueTask<Result<ReviewReceipt?>> Newest(long repoId, int number, CancellationToken cancellationToken) => ValueTask.FromResult<Result<ReviewReceipt?>>(Value);

        public ValueTask<Result<bool>> Append(ReviewReceipt receipt, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
