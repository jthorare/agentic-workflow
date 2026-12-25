using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Text from Linear drawn plain: escape sequences, control characters and bidirectional marks are dropped, and nothing else is.</summary>
[Lane(TestLane.Unit)]
public sealed class UntrustedTextTests
{
    [Theory]
    [InlineData("plain words", "plain words")]
    [InlineData("\u001B[31mred\u001B[0m text", "red text")]
    [InlineData("\u001B[1;38;5;196mbold", "bold")]
    [InlineData("\u009B31mred", "red")]
    [InlineData("a\u001B]0;title\u0007b", "ab")]
    [InlineData("a\u001B]8;;https://evil.example\u001B\\link\u001B]8;;\u001B\\b", "alinkb")]
    [InlineData("bell\u0007 and null\u0000 and del\u007F", "bell and null and del")]
    [InlineData("user\u202Egnp.exe", "usergnp.exe")]
    [InlineData("a\u2066b\u2069c\u200Ed\u200Fe\u061Cf", "abcdef")]
    [InlineData("tab\there", "tab here")]
    [InlineData("two\r\nlines\nand\rmore", "two lines and more")]
    [InlineData("lone escape \u001B then", "lone escape  then")]
    [InlineData("cut short \u001B[12", "cut short ")]
    public void A_line_loses_its_escape_sequences_controls_and_bidi_marks(string text, string plain) => Assert.Equal(plain, UntrustedText.Line(text));

    [Fact]
    public void A_block_keeps_its_line_feeds_and_tabs_and_turns_crlf_into_lf() =>
        Assert.Equal("one\n\ttwo\nthree", UntrustedText.Block("one\r\n\ttwo\u001B[2J\nthree\u0008"));

    [Fact]
    public void An_operating_system_command_never_ended_stops_at_the_end_of_its_line() =>
        Assert.Equal("a\nnext line", UntrustedText.Block("a\u001B]0;never ended\nnext line"));

    [Fact]
    public void An_emoji_sequence_keeps_its_zero_width_joiner()
    {
        const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

        Assert.Equal(Family, UntrustedText.Line(Family));
    }

    [Fact]
    public void Clean_text_is_handed_back_as_it_came()
    {
        const string Text = "Nothing to drop: ünïcödé, 日本語, 100%.";

        Assert.Same(Text, UntrustedText.Line(Text));
    }
}
