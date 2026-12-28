using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A press merges only once the review of this very head is done.</summary>
public sealed partial class MergeCardServiceTests
{
    private readonly Receipts _receipts = new();

    [Fact]
    public async Task A_head_nobody_reviewed_merges_nothing_and_says_so()
    {
        var pull = Green(1);
        Unreviewed(1, pull);
        var card = await Card(pull);

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-003", refused.Error.Code);
        Assert.Contains("The review is not done", refused.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("APPROVED", Pushed)]
    [InlineData("CHANGES_REQUESTED", Head)]
    [InlineData("COMMENTED", Head)]
    public async Task A_review_that_does_not_approve_this_head_merges_nothing(string state, string commit)
    {
        var pull = Green(1);
        Reviewed(1, pull, state, commit);

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-003", refused.Error.Code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_receipt_counts_only_when_review_readiness_would_take_it(bool verified)
    {
        var pull = Green(1);
        Unreviewed(1, pull);
        var files = (await _forge.Files(Link(1), Token)).Value;
        _receipts.Value = new ReviewReceipt(4242, 1, Base, Base, Head, PullDiff.Digest(files)!, "ses_reviewer", "sealed", verified);

        var pressed = await Press(await Card(pull));

        Assert.Equal((verified, verified ? 1 : 0), (pressed.IsSuccess, _forge.Merges.Count));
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
