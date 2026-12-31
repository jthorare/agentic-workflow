using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column's skill is finished when the card's agent says so, and only then.</summary>
[Lane(TestLane.Unit)]
public sealed class ColumnSequenceTests
{
    private const string Launch = "LCH-00000000000000000000000000000001";
    private const long Entry = 7;

    private static ColumnSequence Sent(int position = 1) =>
        new(Entry, [new BoardColumnSkill("rootCause"), new BoardColumnSkill("review")], position, Launch);

    [Fact]
    public void The_card_says_which_skill_of_how_many_runs() => Assert.Equal("2 of 2: review", Sent(2).Line());

    [Fact]
    public void The_agent_of_the_card_finishes_the_skill_that_was_sent()
    {
        var finished = Sent().Finish("rootCause", ColumnReport.Done, Launch, Entry);

        Assert.True(finished.IsSuccess, finished.IsError ? finished.Error.Message : null);
        Assert.Equal(ColumnReport.Done, finished.Value.Reported);
        Assert.Equal("1 of 2: rootCause - done", finished.Value.Line());
    }

    [Theory]
    [InlineData(ColumnReport.Blocked, "1 of 2: rootCause - blocked")]
    [InlineData(ColumnReport.NeedsAnswer, "1 of 2: rootCause - needs your answer")]
    public void The_card_says_when_the_agent_cant_go_on(ColumnReport report, string line) =>
        Assert.Equal(line, Sent().Finish("rootCause", report, Launch, Entry).Value.Line());

    [Theory]
    [InlineData("review", Launch, Entry, "rootCause")]                                    // another skill than the current one
    [InlineData("rootCause", "LCH-00000000000000000000000000000002", Entry, "agent")]     // another agent than the one it was sent to
    [InlineData("rootCause", Launch, Entry + 1, "moved")]                                 // the card left that stay
    public void A_report_that_does_not_fit_changes_nothing_and_says_why(string skill, string launch, long entry, string why)
    {
        var refused = Sent().Finish(skill, ColumnReport.Done, launch, entry);

        Assert.True(refused.IsError);
        Assert.Contains(why, refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_skill_that_was_not_sent_yet_cant_be_finished()
    {
        var refused = (Sent() with { Launch = null }).Finish("rootCause", ColumnReport.Done, Launch, Entry);

        Assert.True(refused.IsError);
        Assert.Contains("not sent", refused.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_report_is_answered_as_already_reported()
    {
        var done = Sent().Finish("rootCause", ColumnReport.Done, Launch, Entry).Value;

        var again = done.Finish("rootCause", ColumnReport.Blocked, Launch, Entry);

        Assert.True(again.IsError);
        Assert.Contains("already", again.Error.Message, StringComparison.Ordinal);
    }
}
