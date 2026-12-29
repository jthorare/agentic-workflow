using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A text taller than Claude Code's box scrolls it: the row with the mark is gone and the rule above says how much (issue 7159).</summary>
[Lane(TestLane.Unit)]
public sealed class ScrolledBoxTests
{
    private const string Rule = "\u2500\u2500\u2500\u2500\n";
    private const string Line = "please read the whole change once more, then merge main, strict build and your own classes, push once and send me the head.";
    private const string Said = "\u276F 1. an older message\n\nDone.\n\n";
    private const string Box = Said + "\u2500\u2500\u2500 \u2191 3 more " + Rule + "  merge main, strict build and your own classes, push once and\n  send me the head.\n" + Rule + "  -- INSERT --\n";

    [Fact]
    public void A_scrolled_box_shows_the_end_of_the_text() => Assert.True(AgentInputBox.Holds(Box, Line));

    [Fact]
    public void A_scrolled_box_that_ends_in_something_else_does_not_hold_the_text() => Assert.False(AgentInputBox.Holds(Box, "another message that was typed just now"));

    [Fact]
    public void A_numbered_row_above_a_scrolled_box_is_no_list()
    {
        Assert.False(AgentInputBox.AsksToPick(Box));
        Assert.False(AgentInputBox.MarksAnother(Box, Line));
    }

    [Fact]
    public async Task A_long_text_gets_Enter() => Assert.True(await AgentPrompt.Shows(Terminal(Box), Line));

    [Fact]
    public async Task Nothing_is_typed_into_a_scrolled_box_that_holds_a_draft() => Assert.Equal(CardReplySend.Draft, (await AgentPrompt.Ready(Terminal(Box), Box)).Hindrance);

    // a person's draft can have empty lines where the box begins
    [Theory]
    [InlineData("\n")]
    [InlineData("\n  my own words\n")]
    [InlineData("  Try \"this\" first\n")]
    public async Task A_scrolled_draft_is_a_draft_whatever_its_first_row_shows(string shown)
    {
        var box = "\u2500\u2500\u2500 \u2191 3 more " + Rule + shown + Rule;

        Assert.True(AgentInputBox.Holds(box, Line).HasValue);
        Assert.Equal(CardReplySend.Draft, (await AgentPrompt.Ready(Terminal(box), box)).Hindrance);
    }

    private static PromptTerminal Terminal(string screen) =>
        new(() => ValueTask.FromResult<string?>(screen), static _ => ValueTask.FromResult(true), static _ => ValueTask.FromResult(true), static () => ValueTask.CompletedTask, static () => false);
}
