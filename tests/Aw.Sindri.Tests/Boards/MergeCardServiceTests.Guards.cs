using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>What else keeps a press from merging, and what a lost answer says.</summary>
public sealed partial class MergeCardServiceTests
{
    private const string RequestUuid = "3f2b8a10-5c1e-4d7a-9b61-0a4c2e8f9d11";

    private readonly Seats _seats = new();

    [Theory]
    [InlineData("acme/api#9", "main", "SND-MERGE-002")]
    [InlineData("acme/api#1", "release", "SND-MERGE-002")]
    [InlineData(null, "main", "SND-CLI-003")]
    [InlineData("acme/api#1", null, "SND-CLI-003")]
    public async Task A_press_merges_only_the_pull_request_and_base_it_was_shown(string? shownPull, string? shownBase, string code)
    {
        var card = await Card(Green(1));

        var refused = await Press(Shown(card) with { Pull = shownPull, Base = shownBase });

        Assert.Empty(_forge.Merges);
        Assert.Equal(code, refused.Error.Code);
    }

    [Theory]
    [InlineData("acme/other")]
    [InlineData(null)]
    public async Task A_pull_request_outside_the_boards_repository_merges_nothing(string? boardRepo)
    {
        var refused = await Press(await Card(Green(1), boardRepo));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-005", refused.Error.Code);
    }

    [Fact]
    public async Task A_hands_off_card_merges_nothing()
    {
        var card = await Card(Green(1));
        _ = (await _rig.H.Cards().SetHandsOff(new BoardCardFlagging(card, HandsOff: true), Token)).Value;
        await _rig.H.Boards.CatchUp();

        var refused = await Press(card);

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-BOARD-003", refused.Error.Code);
    }

    [Fact]
    public async Task A_card_with_an_open_question_merges_nothing()
    {
        _seats.Asks = true;

        var refused = await Press(await Card(Green(1)));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-004", refused.Error.Code);
    }

    [Fact]
    public async Task A_merged_pull_request_is_named_as_merged_when_asked_again()
    {
        var card = await Card(Green(1));
        _ = await Press(card);

        var looked = await new GetCardMergeService(_rig.H.Cards(), Look(), new InMemoryProfiles()).Handle(new GetCardMergeRequest(card.Value), Token);

        Assert.Contains("acme/api#1 is already merged", looked.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("nothing was merged", looked.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task An_approval_without_write_access_or_from_a_bot_merges_nothing(bool canWrite, bool bot)
    {
        var pull = Green(1);
        Reviewed(1, pull, "APPROVED", Head, canWrite, bot);

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-003", refused.Error.Code);
    }

    [Fact]
    public async Task A_lost_answer_to_a_merge_that_happened_is_a_success()
    {
        var card = await Card(Green(1));
        _forge.MergeFailure = Unreachable;
        _forge.MergeLandsAnyway = true;

        var pressed = await Press(card);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
    }

    [Fact]
    public async Task A_lost_answer_that_cannot_be_checked_does_not_say_nothing_was_merged()
    {
        var card = await Card(Green(1));
        _forge.MergeFailure = Unreachable;
        _forge.GetFailureAfterMerge = Unreachable;

        var pressed = await Press(card);

        Assert.Equal("SND-MERGE-006", pressed.Error.Code);
        Assert.DoesNotContain("nothing was merged", pressed.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_merge_the_forge_blocks_says_nothing_was_merged()
    {
        var card = await Card(Green(1));
        _forge.MergeStatus = PullMergeStatus.Blocked;

        var pressed = await Press(card);

        Assert.Equal("SND-MERGE-005", pressed.Error.Code);
    }

    [Fact]
    public async Task The_question_names_who_approved()
    {
        var card = await Card(Green(1));

        var looked = await new GetCardMergeService(_rig.H.Cards(), Look(), new InMemoryProfiles()).Handle(new GetCardMergeRequest(card.Value), Token);

        Assert.Equal(("reviewer", "main"), (looked.Value.Reviewer, looked.Value.Base));
    }

    // why: the card shows the newest run, so a refusal here names the check that the card may show as passed
    [Theory]
    [InlineData("cancelled", null)]
    [InlineData("pending", "SND-MERGE-005")]
    [InlineData("failure", "SND-MERGE-005")]
    [InlineData("timed_out", "SND-MERGE-005")]
    public async Task Of_the_runs_a_newer_one_replaced_only_a_cancelled_one_is_left_out(string older, string? code)
    {
        var pull = Green(1);
        Reviewed(1, pull, "APPROVED", pull.HeadSha);
        _forge.Observations[Link(1)] = _forge.Observations[Link(1)] with
        {
            Checks = [new ObservedPullCheck("build", IsStatus: false, 1, older) { Replaced = true }, new ObservedPullCheck("build", IsStatus: false, 1, "success")],
        };

        var merged = await Press(await Card(pull));

        Assert.Equal(code, merged.IsError ? merged.Error.Code : null);
        Assert.Equal(code is null ? 1 : 0, _forge.Merges.Count);
        Assert.True(code is null || merged.Error.Message.Contains("'build'", StringComparison.Ordinal), "the refusal names the check");
    }

    [Theory]
    [InlineData("cancelled")]
    [InlineData("skipped")]
    [InlineData("stale")]
    [InlineData("startup_failure")]
    public async Task A_head_whose_checks_did_not_run_to_a_pass_merges_nothing(string conclusion)
    {
        var pull = Green(1);
        Observed(1, pull, [], conclusion);

        var refused = await Press(await Card(pull));

        Assert.Empty(_forge.Merges);
        Assert.Equal("SND-MERGE-005", refused.Error.Code);
    }

    [Fact]
    public async Task A_recorded_review_with_unproven_authors_says_so()
    {
        var pull = Green(1);
        Unreviewed(1, pull);
        var files = (await _forge.Files(Link(1), Token)).Value;
        _receipts.Value = new ReviewReceipt(4242, 1, Base, Base, Head, PullDiff.Digest(files)!, "ses_reviewer", "sealed", AuthorsVerified: false);

        var refused = await Press(await Card(pull));

        Assert.Contains("A Sindri review of this head is recorded", refused.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not done", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Requested_changes_say_so()
    {
        var pull = Green(1);
        Reviewed(1, pull, "CHANGES_REQUESTED", Head);

        var refused = await Press(await Card(pull));

        Assert.Contains("Changes were asked for", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_board_without_a_repository_says_what_to_do()
    {
        var refused = await Press(await Card(Green(1), boardRepo: null));

        Assert.Contains("sindri board create <name> --repo", refused.Error.Message, StringComparison.Ordinal);
    }

    private static Error Unreachable => new("SND-FORGE-004", ErrorKind.Unavailable, "GitHub can't be reached");

    private static MergeCardRequest Shown(BoardCardId card) => new(Head, MergeRequestId.From(RequestUuid), card.Value, "acme/api#1") { Base = "main" };

    private CardMergeLook Look() => new(_forge, _receipts, _rig.H.Boards.Views.Views, _seats);

    private async Task<Result<MergeCardResponse>> Press(MergeCardRequest request)
    {
        using var entered = _rig.H.Boards.Slice.Callers.Enter(A.Caller().Human().Build());
        var service = new MergeCardService(_rig.H.Boards.Slice.Callers, _rig.H.Cards(), _rig.Gate, _forge, new InMemoryProfiles(), _rig.H.Boards.Slice.Clock, Look());
        return await service.Handle(request, Token);
    }

    private sealed class Seats : ICardSeats
    {
        internal bool Asks { get; set; }

        public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(card);
            return ValueTask.FromResult<Result<CardAgentSeat>>(new CardAgentSeat(Generation: 0, "none", Asks ? "asking" : "none", "none", Resumable: false, Queued: 0, []));
        }
    }
}
