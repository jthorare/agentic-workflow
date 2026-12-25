using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>What a card says about its parent and its subtasks (#6090).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardFamilyTests
{
    [Fact]
    public void A_parent_card_says_how_many_are_done_and_lists_the_canceled_one_as_not_counted()
    {
        BoardSubtaskView[] children = [new("ENG-2", "Refund button", "completed", "Done", "Website"), new("ENG-3", "Refund by phone", "canceled", "Canceled")];

        var family = BoardFamily.Of(Card() with { Subtasks = new BoardSubtasksView(1, 1, children) });

        Assert.Equal(("1 of 1 done", "1 of 1 done"), (family.Line, family.Summary));
        Assert.Equal(
            [new BoardSubtaskRow("Refund button", "Done · board Website", IsDone: true, IsStarted: false, IsCanceled: false), new BoardSubtaskRow("Refund by phone", "Canceled, not counted", IsDone: false, IsStarted: false, IsCanceled: true)],
            family.Rows);
    }

    [Fact]
    public void A_subtask_card_names_its_parent()
    {
        var family = BoardFamily.Of(Card() with { PartOf = "ENG-1" });

        Assert.Equal(("Part of ENG-1", false), (family.Line, family.HasRows));
    }

    private static BoardCardView Card() => new(new BoardCardRowView("crd-1", "Todo", "Refunds"));
}
