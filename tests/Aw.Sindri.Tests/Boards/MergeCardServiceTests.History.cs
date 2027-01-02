using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A merge from a card stays in the card's history.</summary>
public sealed partial class MergeCardServiceTests
{
    [Fact]
    public async Task A_merge_leaves_one_line_in_the_cards_history()
    {
        var card = await Card(Green(1));

        var pressed = await Press(card);
        _ = await Press(card);

        var line = Assert.Single(await MergeLines(card));
        Assert.Equal(1, _rig.H.Count(EventTypes.BoardCardMerged));
        Assert.Equal((BoardCardChange.Updated, BoardCardTarget.OfPr("acme/api#1")), (line.Change, line.Target));
        Assert.Equal($"merged acme/api#1 at {Head[..7]}", line.Reason);
        Assert.Equal(A.Caller().Human().Build().Actor, line.Actor);
        Assert.Equal(pressed.Value.AllowedBy.At, line.At);
    }

    [Fact]
    public async Task A_press_that_merges_nothing_leaves_no_line()
    {
        var pull = Green(1);
        pull.Draft = true;
        var card = await Card(pull);

        _ = await Press(card);

        Assert.Empty(await MergeLines(card));
        Assert.Equal(0, _rig.H.Count(EventTypes.BoardCardMerged));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_merge_without_an_answer_leaves_its_own_line(bool unreadable)
    {
        var card = await Card(Green(1));
        _forge.MergeFailure = Unreachable;
        _forge.GetFailureAfterMerge = unreadable ? Unreachable : null;

        _ = await Press(card);

        Assert.Equal((1, 0), (_rig.H.Count(EventTypes.BoardCardMergeUnanswered), _rig.H.Count(EventTypes.BoardCardMerged)));
        var line = Assert.Single(await MergeLines(card));
        Assert.Equal($"Merge asked for; GitHub gave no answer (acme/api#1 at {Head[..7]})", line.Reason);
        Assert.Equal(A.Caller().Human().Build().Actor, line.Actor);
    }

    [Fact]
    public async Task A_pull_request_found_already_merged_leaves_no_line()
    {
        var pull = Green(1);
        var card = await Card(pull);
        pull.State = PullState.Merged;

        var pressed = await Press(card);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        Assert.True(pressed.Value.AlreadyMerged);
        Assert.Empty(await MergeLines(card));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_refused_merge_of_a_pull_request_somebody_else_merged_says_already_merged_and_leaves_no_line(bool blocked)
    {
        var card = await Card(Green(1));
        _forge.MergeLandsAnyway = true;
        if (blocked)
        {
            _forge.MergeStatus = PullMergeStatus.Blocked;
        }
        else
        {
            _forge.MergeFailure = SindriErrors.ForgeRepoRefused.With("AW-FORGE-009: not allowed");
        }

        var pressed = await Press(card);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        Assert.True(pressed.Value.AlreadyMerged);
        Assert.Empty(await MergeLines(card));
    }

    [Fact]
    public async Task A_reviewed_head_pressed_as_unreviewed_is_kept_as_reviewed()
    {
        var card = await Card(Green(1));

        _ = await Press(Shown(card) with { Unreviewed = true });

        var line = Assert.Single(await MergeLines(card));
        Assert.Equal($"merged acme/api#1 at {Head[..7]}", line.Reason);
    }

    [Fact]
    public async Task A_merge_without_a_review_and_without_an_answer_says_both()
    {
        var pull = Green(1);
        Unreviewed(1, pull);
        var card = await Card(pull);
        _forge.MergeFailure = Unreachable;

        _ = await Press(Shown(card) with { Unreviewed = true });

        var line = Assert.Single(await MergeLines(card));
        Assert.Equal($"Merge asked for; GitHub gave no answer (acme/api#1 at {Head[..7]}, without a review)", line.Reason);
    }

    private async Task<IReadOnlyList<BoardCardHistoryRow>> MergeLines(Core.Ids.BoardCardId card)
    {
        var detail = await _rig.H.Detail(card);
        return [.. detail.History.Where(static l => l.Reason?.StartsWith("merged ", StringComparison.Ordinal) == true || l.Reason?.StartsWith("Merge asked for", StringComparison.Ordinal) == true)];
    }
}
