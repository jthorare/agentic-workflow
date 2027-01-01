using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Reading framed and scrolled agent input boxes (issue 7159).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentInputBoxTests
{
    private const string BottomRule = "─────────────────────────────────────\n";
    private const string LongMessage =
        "Please finish the card cleanly: rebase onto origin/main, verify every analyzer rule, " +
        "run the unit and integration suites for the touched classes, check the architecture tests, " +
        "merge main, strict build and your own classes, push once and send me the head.";

    [Theory]
    [InlineData("─── ↑ 3 more ────────────────────────", "  merge main, strict build and your own classes, push once and\n  send me the head.")]
    [InlineData("─── ↑ 12 more ───   ", "  merge main, strict build and your own classes, push once and\n  send me the head.")]
    [InlineData("─ ↑ 1 more ─", "sses, push once and\nsend me the head.")]
    [InlineData("─── ↑ 4 more", "  merge main, strict build and your own classes, push once and\n  send me the head.")]
    public void A_scrolled_box_without_a_prompt_mark_holds_the_end_of_a_long_message(string topRule, string body)
    {
        var screen = "Done.\n" + topRule + "\n" + body + "\n" + BottomRule;

        Assert.True(AgentInputBox.Holds(screen, LongMessage));
    }

    // as Claude Code 2.1.358 draws it; a narrow pane shortens the name and leaves out the line before it
    [Theory]
    [InlineData("─── ↑ 2 more ──────────────────────── snd-LCH-ffa2edfaad4f370390219938d961eb06 ─")]
    [InlineData("─── ↑ 2 more ──── fix the login page ─")]
    [InlineData("─── ↑ 10 more  snd-LCH-ffa2edfaad4f370390… ─")]
    public void A_scrolled_box_of_a_named_session_holds_the_end_of_a_long_message(string topRule)
    {
        var screen = "Done.\n" + topRule + "\n  merge main, strict build and your own classes, push once and\n  send me the head.\n" + BottomRule;

        Assert.True(AgentInputBox.Holds(screen, LongMessage));
    }

    [Theory]
    [InlineData("  completely different text sitting in the box right now.")]
    [InlineData("  Please finish the card cleanly: rebase onto origin/main, but end differently.")]
    [InlineData("  [Pasted Content 1500 chars]")]
    [InlineData("   ")]
    public void A_scrolled_box_whose_end_does_not_match_returns_false(string body)
    {
        var screen = "Done.\n─── ↑ 3 more ────────────────────────\n" + body + "\n" + BottomRule;

        Assert.False(AgentInputBox.Holds(screen, LongMessage));
    }

    [Fact]
    public void A_scrolled_box_does_not_match_a_blank_line()
    {
        const string screen = "Done.\n─── ↑ 3 more ────────────────────────\n  merge main, strict build and your own classes, push once and\n  send me the head.\n" + BottomRule;

        Assert.False(AgentInputBox.Holds(screen, "   "));
    }

    [Theory]
    [InlineData("─── ↓ 3 more ───\n  merge main, strict build and your own classes, push once and\n  send me the head.\n" + BottomRule)]
    [InlineData("─── ↑ 3 more things ───\n  merge main, strict build and your own classes, push once and\n  send me the head.\n" + BottomRule)]
    [InlineData("───\n  merge main, strict build and your own classes, push once and\n  send me the head.\n" + BottomRule)]
    [InlineData("─── ↑ 3 more ───\n" + BottomRule)]
    public void A_non_scrolled_or_empty_rule_without_a_mark_is_not_a_box(string screen) =>
        Assert.Null(AgentInputBox.Holds(screen, LongMessage));

    [Fact]
    public void A_scrolled_command_box_holds_only_a_matching_tail()
    {
        const string command = "!git fetch origin && git merge origin/main && dotnet test --filter-class AgentInputBoxTests && echo done-now";
        const string matching = "─── ↑ 2 more ───\n  --filter-class AgentInputBoxTests && echo done-now\n" + BottomRule;
        const string other = "─── ↑ 2 more ───\n  --filter-class OtherTests && echo wrong-tail\n" + BottomRule;

        Assert.True(AgentInputBox.Holds(matching, command));
        Assert.False(AgentInputBox.Holds(other, command));
    }

    [Fact]
    public void An_older_numbered_list_above_a_scrolled_box_does_not_block_the_message()
    {
        const string screen =
            "Which one?\n❯ 1. Yes\n  2. No\nDone.\n" +
            "─── ↑ 3 more ────────────────────────\n" +
            "  merge main, strict build and your own classes, push once and\n" +
            "  send me the head.\n" +
            BottomRule;

        Assert.False(AgentInputBox.AsksToPick(screen));
        Assert.False(AgentInputBox.MarksAnother(screen, LongMessage));
    }

    [Fact]
    public void A_permission_prompt_below_a_scrolled_box_still_blocks_enter()
    {
        const string screen =
            "─── ↑ 3 more ────────────────────────\n" +
            "  merge main, strict build and your own classes, push once and\n" +
            "  send me the head.\n" +
            BottomRule +
            "Which one?\n❯ 1. Yes\n  2. No\n";

        Assert.True(AgentInputBox.AsksToPick(screen));
        Assert.True(AgentInputBox.MarksAnother(screen, LongMessage));
    }

    [Theory]
    [InlineData("─── ↑ 3 more ───\n\n  merge main, strict build\n" + BottomRule + "  -- INSERT --\n")]
    [InlineData("─── ↑ 3 more ───\n   \n" + BottomRule + "  -- INSERT --\n")]
    [InlineData("─── ↑ 3 more ─── snd-LCH-ffa2edfa ─\n  merge main, strict build\n" + BottomRule + "  -- INSERT --\n")]
    public void A_scrolled_box_with_blank_visible_lines_reads_as_a_draft_without_crashing(string screen)
    {
        var read = PromptScreen.Read(screen);

        Assert.NotNull(read.Typed);
        Assert.NotEmpty(read.Typed);
        Assert.Equal(PromptMode.Insert, read.Mode);
    }

    [Fact]
    public async Task Agent_prompt_shows_returns_true_for_matching_scrolled_box_and_false_for_mismatch()
    {
        const string matching =
            "Which one?\n❯ 1. Yes\n  2. No\nDone.\n" +
            "─── ↑ 3 more ────────────────────────\n" +
            "  merge main, strict build and your own classes, push once and\n" +
            "  send me the head.\n" +
            BottomRule;
        const string mismatch =
            "Done.\n" +
            "─── ↑ 3 more ────────────────────────\n" +
            "  something else at the bottom of the box.\n" +
            BottomRule;

        Assert.True(await Shows(LongMessage, matching));
        Assert.False(await Shows(LongMessage, mismatch));
    }

    [Fact]
    public async Task An_antigravity_framed_prompt_box_is_detected_and_verified()
    {
        const string empty = "OK\n────────────────────\n> \n────────────────────\n-- INSERT --\n";
        const string bare = "OK\n────────────────────\n>\n────────────────────\n-- INSERT --\n";
        const string holding = "OK\n────────────────────\n> /rootCause\n────────────────────\n-- INSERT --\n";
        const string withFooter = "OK\n────────────────────\n> /rootCause\n────────────────────\n  > hint footer\n";

        Assert.False(AgentInputBox.Holds(empty, "/rootCause"));
        Assert.False(AgentInputBox.Holds(bare, "/rootCause"));
        Assert.True(AgentInputBox.Holds(holding, "/rootCause"));
        Assert.True(AgentInputBox.MarksBox(holding));
        Assert.True(AgentInputBox.MarksBox(withFooter));
        Assert.True(await Shows("/rootCause", holding));
        Assert.False(await Shows("/rootCause", empty));
    }

    [Fact]
    public void A_blockquote_or_non_prompt_gt_line_never_hides_pickers_or_codex_boxes()
    {
        const string pickerWithGtBelow = "Which one?\n❯ 1. Yes\n  2. No\n  > footer hint\n";
        const string pickerWithUnclosedGtRule = "Which one?\n❯ 1. Yes\n  2. No\n────────────────────\n> Esc to cancel\n";
        const string codexWithRuleAndQuote = "────────────────────\n> Note: quote\n────────────────────\n\n› \n  gpt-6-astra · ~/repo\n";
        const string conflictMarker = "────────────────────\n>>>>>>> HEAD\n────────────────────\n";
        const string shellPrompt = "────────────────────\n>_\n────────────────────\n";

        Assert.True(AgentInputBox.AsksToPick(pickerWithGtBelow));
        Assert.True(AgentInputBox.MarksAnother(pickerWithGtBelow, "hello"));
        Assert.True(AgentInputBox.AsksToPick(pickerWithUnclosedGtRule));
        Assert.True(AgentInputBox.MarksAnother(pickerWithUnclosedGtRule, "hello"));
        Assert.Null(AgentInputBox.Holds(codexWithRuleAndQuote, "hello"));
        Assert.Null(PromptScreen.Read(codexWithRuleAndQuote).Typed);
        Assert.Null(AgentInputBox.Holds(conflictMarker, "HEAD"));
        Assert.Null(AgentInputBox.Holds(shellPrompt, "_"));
    }

    private static ValueTask<bool?> Shows(string line, string screen) => AgentPrompt.Shows(
        new PromptTerminal(
            () => ValueTask.FromResult<string?>(screen),
            static _ => ValueTask.FromResult(true),
            static _ => ValueTask.FromResult(true),
            static () => ValueTask.CompletedTask,
            static () => false),
        line,
        boxed: true);
}
