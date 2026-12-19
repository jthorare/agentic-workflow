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
