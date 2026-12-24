using Aw.Meta.Core.Coordination;

namespace Aw.Meta.Tests.LaneRecycle;

// #5491: the one row that tells a lane at its prompt with background agents from a lane in a turn. Both have status "busy".
public sealed class BackgroundWaitRowTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(12)]
    public void The_wait_line_right_above_an_empty_input_box_gives_the_number_of_agents(int agents) =>
        Assert.Equal(agents, BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.Waiting(agents)));

    [Fact, Trait("Lane", "unit")]
    public void A_turn_s_own_row_above_the_box_is_not_a_wait_though_an_older_wait_line_is_on_the_screen() =>
        Assert.Null(BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.InTurn()));

    [Fact, Trait("Lane", "unit")]
    public void A_cleared_screen_with_the_agent_list_under_the_box_is_not_a_wait() =>
        Assert.Null(BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.Cleared()));

    [Fact, Trait("Lane", "unit")]
    public void Text_typed_in_the_box_is_not_a_wait_somebody_is_typing() =>
        Assert.Null(BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.Waiting().Replace("\n❯ \n", "\n❯ one more thing\n", StringComparison.Ordinal)));

    // A pane 40 to 43 columns wide can't show the 42 to 44 column line on one row. These screens are assembled, not seen on a live pane:
    // the line split at its last space that fits, cut at the width, and cut with an ellipsis in the last column.
    [Theory, Trait("Lane", "unit")]
    [InlineData(40, 1)]
    [InlineData(41, 2)]
    [InlineData(43, 12)]
    [InlineData(44, 12)]
    [InlineData(44, 1)]
    public void A_wait_line_wider_than_the_pane_is_read_split_over_two_rows_or_cut(int width, int agents)
    {
        var row = RecycleBackgroundAgentTests.WaitRow(agents);
        var fits = row.Length <= width;
        var space = fits ? -1 : row.LastIndexOf(' ', width - 1);
        var split = fits ? row : row[..space] + "\n" + row[(space + 1)..];
        var cut = fits ? row : row[..width];
        var ellipsis = fits ? row : row[..(width - 1)] + "…";

        Assert.Equal(agents, BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.WaitingWith(split)));
        Assert.Equal(agents, BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.WaitingWith(cut)));
        Assert.Equal(agents, BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.WaitingWith(ellipsis)));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("✻ Waiting for 1 backgr…")]
    [InlineData("✻ Waiting for 1 background agen")]
    [InlineData("✻ Waiting for 1 background agent to\nfinish soon")]
    [InlineData("✻ Waiting for 1 background agent to\n\nfinish")]
    [InlineData("● Waiting for 1 background agent to\nfinish")]
    [InlineData("✻ Waiting for 1 background agent to finish\nfinish")]
    [InlineData("✻ Waiting for 1 background agents and more")]
    public void A_split_or_cut_row_that_is_not_the_whole_wait_line_is_not_a_wait(string rows) =>
        Assert.Null(BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.WaitingWith(rows)));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/clear", 1)]
    [InlineData("/clear and more", null)]
    [InlineData("one more thing", null)]
    public void A_box_that_holds_exactly_the_line_the_caller_typed_counts_as_empty(string inBox, int? agents) =>
        Assert.Equal(agents, BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.Waiting().Replace("\n❯ \n", $"\n❯ {inBox}\n", StringComparison.Ordinal), typed: "/clear"));

    [Theory, Trait("Lane", "unit")]
    [InlineData("● Waiting for 1 background agent to finish is what the screen said")]
    [InlineData("● Waiting for 1 background agent to finish")]
    [InlineData("⏺ Waiting for 1 background agent to finish")]
    [InlineData("❯ Waiting for 1 background agent to finish")]
    [InlineData("✻ Waiting for some background agents to finish")]
    [InlineData("✻ Waiting for 0 background agents to finish")]
    [InlineData("  Waiting for 1 background agent to finish")]
    [InlineData("✻ Churned for 2s · done 6:46 PM")]
    public void Any_other_row_above_the_box_is_not_a_wait(string row) =>
        Assert.Null(BackgroundWaitRow.Agents(RecycleBackgroundAgentTests.Waiting().Replace("✻ Waiting for 1 background agent to finish", row, StringComparison.Ordinal)));

    [Fact, Trait("Lane", "unit")]
    public void A_screen_with_no_framed_input_box_is_not_a_wait() =>
        Assert.Null(BackgroundWaitRow.Agents("✻ Waiting for 1 background agent to finish\n\n❯ \n"));
}
