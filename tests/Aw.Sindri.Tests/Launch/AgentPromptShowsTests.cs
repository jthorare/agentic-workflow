using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Whether the text that was typed stands behind the prompt's mark, asked before Enter.</summary>
[Lane(TestLane.Unit)]
public sealed class AgentPromptShowsTests
{
    private const string Rule = "\u2500\u2500\u2500\u2500\n";

    [Theory]
    [InlineData("hello there", "Which one?\n\u276F 1. Yes\n  2. No\n")]
    [InlineData("hello there", "Which one?\n\u203A 1. Yes\n  2. No\n")]
    [InlineData("hello there", "\u2502 Which one?\n\u2502 \u276F 1. Yes\n\u2502   2. No\n")]
    [InlineData("hello there", Rule + "\u276F hello there\n" + Rule + "Which one?\n\u276F 1. Yes\n  2. No\n")]
    [InlineData("Yes", Rule + "\u276F 1. Yes\n  2. No\n" + Rule)]
    [InlineData("1. Yes", "Which one?\n\u203A 1. Yes\n  2. No\n")]
    [InlineData("2. No", "Which one?\n  1. Yes\n\u203A 2. No\n")]
    [InlineData("1. Yes", "Which one?\n\u203A 1. Yes, and more\n")]
    [InlineData("1. Yes, do it now", "Which one?\n\u203A 1. Yes\n  2. No\n")]
    [InlineData("1. Yes", "Which one?\n\u203A 1. Yes\n")]
    [InlineData("1. Yes", "Which one?\n\u203A 1. Yes\n\n\n")]
    [InlineData("1. Yes", "Which one?\n\u203A 1. Yes\n  and keep going\n\n  90% context left\n")]
    public async Task A_mark_on_a_row_that_was_not_typed_is_a_no(string line, string screen) => Assert.False(await Shows(line, screen));

    [Theory]
    [InlineData("1. yes", "Done.\n\n\u203A 1. yes\n\n  90% context left\n")]
    [InlineData("1. yes", "  1. Keep it\n  2. Drop it\n\n\u203A 1. yes\n\n  90% context left\n")]
    [InlineData("1. yes to that 2. run the tests", "Done.\n\n\u203A 1. yes to that\n  2. run the tests\n\n  90% context left\n")]
    public async Task A_typed_text_that_starts_with_a_number_is_no_list(string line, string screen) => Assert.True(await Shows(line, screen, "\u203A \n\n  90% context left\n"));

    [Fact]
    public async Task A_box_whose_mark_is_not_at_the_edge_cannot_be_read() => Assert.Null(await Shows("1. yes", "\u2502 \u203A 1. yes  \u2502\n\u2570\u2500\u2500\u2500\u256F\n"));

    [Fact]
    public async Task A_typed_text_that_starts_with_a_number_shows_in_its_box() => Assert.True(await Shows("1. yes", Rule + "\u276F 1. yes\n" + Rule + "  -- INSERT --\n"));

    [Fact]
    public async Task An_exclamation_mark_is_the_mark_of_a_line_that_starts_with_it()
    {
        const string Box = "\u276F 1. an older message\n\nDone.\n" + Rule + "! git status\n" + Rule;

        Assert.True(await Shows("!git status", Box));
        Assert.False(await Shows("git status", Box));
    }

    private static ValueTask<bool?> Shows(string line, string screen, string? before = null) => AgentPrompt.Shows(
        new PromptTerminal(() => ValueTask.FromResult<string?>(screen), static _ => ValueTask.FromResult(true), static _ => ValueTask.FromResult(true), static () => ValueTask.CompletedTask, static () => false),
        line,
        before: before);
}
