using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>What a card says about its parent and its subtasks (#6090).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardFamilyTests
{
    private static readonly DateTimeOffset _now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_parent_card_says_how_many_are_done_and_lists_the_canceled_one_as_not_counted()
    {
        BoardSubtaskView[] children = [new("ENG-2", "Refund button", "completed", "Done", "Website"), new("ENG-3", "Refund by phone", "canceled", "Canceled")];

        var family = BoardFamily.Of(Card() with { Subtasks = new BoardSubtasksView(1, 1, children) }, _now);

        Assert.Equal(("1 of 1 done", "1 of 1 done"), (family.Line, family.Summary));
        Assert.Equal(
            [new BoardSubtaskRow("Refund button", "Done · board Website", IsDone: true, IsStarted: false, IsCanceled: false), new BoardSubtaskRow("Refund by phone", "Canceled, not counted", IsDone: false, IsStarted: false, IsCanceled: true)],
            family.Rows);
    }

    [Fact]
    public void A_subtask_card_names_its_parent()
    {
        var family = BoardFamily.Of(Card() with { PartOf = "ENG-1" }, _now);

        Assert.Equal(("Part of ENG-1", false), (family.Line, family.HasRows));
    }

    [Fact]
    public void A_duplicate_says_why_it_is_not_counted()
    {
        BoardSubtaskView[] children = [new("ENG-2", "Refund button", "duplicate", "Duplicate")];

        var family = BoardFamily.Of(Card() with { Subtasks = new BoardSubtasksView(0, 0, children) }, _now);

        Assert.Equal(("Duplicate, not counted", true), (family.Rows[0].Note, family.Rows[0].IsCanceled));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-3, true)]
    public void A_count_read_on_another_day_shows_the_date(int days, bool dated)
    {
        var at = _now.AddDays(days);

        var family = BoardFamily.Of(Card() with { Subtasks = new BoardSubtasksView(1, 2, [], at) }, _now);

        var time = at.ToLocalTime().ToString(dated ? "d MMM HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
        Assert.Equal("1 of 2 done · as of " + time, family.Summary);
    }

    private static BoardCardView Card() => new(new BoardCardRowView("crd-1", "Todo", "Refunds"));
}
