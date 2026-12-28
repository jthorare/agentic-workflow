using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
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

    private async Task<IReadOnlyList<BoardCardHistoryRow>> MergeLines(Core.Ids.BoardCardId card)
    {
        var detail = await _rig.H.Detail(card);
        return [.. detail.History.Where(static l => l.Reason?.StartsWith("merged ", StringComparison.Ordinal) == true)];
    }
}
