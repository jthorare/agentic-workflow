using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>What Sindri reads off Claude Code's prompt before it types (issue 7089).</summary>
[Lane(TestLane.Unit)]
public sealed class PromptScreenTests
{
    private const string Rule = "\n────────────────────\n";

    [Theory]
    [InlineData("❯ ", "")]
    [InlineData("❯\u00a0\u001b[2mrun the tests now\u001b[0m", "")]
    [InlineData("❯\u00a0\u001b[7mr\u001b[0;2mun the tests now\u001b[0m", "")]   // Claude draws the cursor on the suggestion's first letter
    [InlineData("❯ Try \"fix the build\"", "")]
    [InlineData("❯ my words", "mywords")]
    [InlineData("❯ \u001b[7mm\u001b[0my words", "mywords")]   // normal mode, the cursor on the first letter
    [InlineData("❯ \u001b[38;5;2mgreen\u001b[39m \u001b[38;2;2;2;2mgrey\u001b[0m", "greengrey")]   // a 2 inside a color doesn't mean dim
    [InlineData("❯ one\n  two", "onetwo")]
    [InlineData("> ", "")]
    [InlineData("\u001b[94m>\u001b[39m \u001b[90mAuto mode: edits & safe commands auto-approved (shift+tab to cycle)\u001b[39m", "")]
    [InlineData("\u001b[94m>\u001b[39m my antigravity words", "myantigravitywords")]
    [InlineData("\u001b[90m> \u001b[38:5:15mcolon color\u001b[39m", "coloncolor")]
    [InlineData("\u001b[90m> \u001b[38;5;15msemi color\u001b[39m", "semicolor")]
    [InlineData("> \u001b[38;5;90mpurple\u001b[39m", "purple")]
    [InlineData("\u001b[90m> \u001b[22mstill muted\u001b[31mred\u001b[0m", "red")]
    public void Only_what_somebody_typed_counts_as_a_draft(string box, string typed) =>
        Assert.Equal(typed, PromptScreen.Read("Done." + Rule + box + Rule + "  -- INSERT --\n").Typed);

    [Theory]
    [InlineData("  -- INSERT -- ⏵⏵ bypass permissions on", "Insert")]
    [InlineData("  -- VISUAL -- ⏵⏵ bypass permissions on", "Visual")]
    [InlineData("  -- VISUAL LINE --", "Visual")]
    [InlineData("  ⏵⏵ bypass permissions on", "Unnamed")]
    public void The_mode_is_named_under_the_box(string below, string mode) =>
        Assert.Equal(mode, PromptScreen.Read("I read -- INSERT -- in a file" + Rule + "❯ " + Rule + below + "\n").Mode.ToString());

    [Theory]
    [InlineData("› my words")]
    [InlineData("$ ls")]
    public void Another_agents_box_is_left_to_the_check_after_typing(string box) => Assert.Null(PromptScreen.Read(Rule + box + Rule).Typed);

    [Fact]
    public void A_box_that_shows_only_the_end_of_a_long_line_holds_it()
    {
        var line = string.Join(' ', Enumerable.Range(1, 200));

        Assert.True(AgentInputBox.Holds(Rule + "❯ " + line[^60..] + Rule, line));
        Assert.False(AgentInputBox.Holds(Rule + "❯ " + Rule, line));
    }

    [Theory]
    [InlineData(CardReplySend.Draft, "draft")]
    [InlineData(CardReplySend.NoLetters, "vim keys")]
    [InlineData(CardReplySend.Asking, "pick an option")]
    public void A_person_reads_why_nothing_was_typed(CardReplySend sent, string word) => Assert.Contains(word, CardReplyRefusals.Reason(sent), StringComparison.Ordinal);

    [Theory]
    [InlineData(CardReplySend.Sent)]
    [InlineData(CardReplySend.Unknown)]
    [InlineData(CardReplySend.Unchecked)]
    [InlineData(CardReplySend.Refused)]
    public void Other_outcomes_have_no_reason_in_the_prompt(CardReplySend sent) => Assert.Null(CardReplyRefusals.Reason(sent));
}
