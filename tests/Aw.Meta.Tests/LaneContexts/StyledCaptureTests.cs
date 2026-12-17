using Aw.Meta.Core.Coordination;

namespace Aw.Meta.Tests.LaneContexts;

// #5440: the box rows are what tmux 3.4 capture-pane -e printed for Claude Code 2.1.351.
public sealed class StyledCaptureTests
{
    private const string Esc = "\u001b";
    private const string Mark = Esc + "[39m❯\u00a0";
    private const string StyledRule = Esc + "[38;5;244m────────" + Esc + "[39m";
    private const string Rule = "────────";

    // The rows framed as Claude draws its box, with output above it and a hint under it.
    private static string Styled(string rows) => $"{Esc}[1m⏺{Esc}[0m Done.\n{StyledRule}\n{rows}\n{StyledRule}\n  {Esc}[2m? for shortcuts{Esc}[0m\n";

    private static string Plain(string rows) => $"⏺ Done.\n{Rule}\n{rows}\n{Rule}\n  ? for shortcuts\n";

    [Theory, Trait("Lane", "unit")]
    [InlineData(Mark + Esc + "[2mRead and continue from the latest digest" + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + Esc + "[2mTry \"how does .env.example work?\"" + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + "real typed text", "❯\u00a0real typed text")]
    [InlineData(Esc + "[38;5;248m❯\u00a0" + Esc + "[39m", "❯\u00a0")]
    [InlineData(Esc + "[38;5;153m❯" + Esc + "[39m 1. Yes, switch", "❯ 1. Yes, switch")]
    public void A_box_keeps_what_is_typed_and_drops_what_Claude_only_suggests(string box, string expected) =>
        Assert.Equal(Plain(expected), StyledCapture.Plain(Styled(box)));

    [Fact, Trait("Lane", "unit")]
    public void A_suggestion_that_wraps_is_dropped_down_to_the_lower_rule() =>
        Assert.Equal(Plain("❯\u00a0\n\n"), StyledCapture.Plain(Styled($"{Mark}{Esc}[2mRead and continue from{Esc}[0m\n  {Esc}[2mthe latest digest and then{Esc}[0m\n{Esc}[2m  run the tests{Esc}[0m")));

    [Theory, Trait("Lane", "unit")]
    [InlineData(Mark + "/cl" + Esc + "[2mear" + Esc + "[0m", "❯\u00a0/clear")]
    [InlineData(Mark + Esc + "[2mdim first row" + Esc + "[0m\n  typed second row", "❯\u00a0dim first row\n  typed second row")]
    public void A_box_with_any_text_that_is_not_dim_stays_whole(string box, string expected) =>
        Assert.Equal(Plain(expected), StyledCapture.Plain(Styled(box)));

    // Without the terminal's own cursor Claude draws one: the suggestion's first letter in reverse video, and not dim.
    [Theory, Trait("Lane", "unit")]
    [InlineData(Mark + Esc + "[7mr" + Esc + "[0;2mun the tests now" + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + Esc + "[7mr" + Esc + "[27;2mun the tests now" + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + Esc + "[0;7;39mr" + Esc + "[0m" + Esc + "[2mun the tests now" + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + Esc + "[7m\U0001F600" + Esc + "[0;2m run the tests now" + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + Esc + "[7mr" + Esc + "[0;2mun the tests" + Esc + "[0m\n  " + Esc + "[2mand push" + Esc + "[0m", "❯\u00a0\n")]
    public void A_suggestion_under_a_drawn_cursor_is_dropped(string box, string expected) =>
        Assert.Equal(Plain(expected), StyledCapture.Plain(Styled(box)));

    [Theory, Trait("Lane", "unit")]
    [InlineData(Mark + Esc + "[7m " + Esc + "[0m", "❯\u00a0")]
    [InlineData(Mark + Esc + "[7mr" + Esc + "[0m", "❯\u00a0r")]
    [InlineData(Mark + Esc + "[7mr" + Esc + "[0mun it", "❯\u00a0run it")]
    [InlineData(Mark + "run it" + Esc + "[7m " + Esc + "[0m", "❯\u00a0run it")]
    [InlineData(Mark + Esc + "[7mru" + Esc + "[0;2mn it" + Esc + "[0m", "❯\u00a0run it")]
    [InlineData(Mark + "r" + Esc + "[2mun it" + Esc + "[0m", "❯\u00a0run it")]
    [InlineData(Mark + Esc + "[7m" + Esc + "[27mr" + Esc + "[2mun it" + Esc + "[0m", "❯\u00a0run it")]
    [InlineData(Mark + Esc + "[38;5;7mr" + Esc + "[0;2mun it" + Esc + "[0m", "❯\u00a0run it")]
    [InlineData(Mark + Esc + "[2mr" + Esc + "[0;7mu" + Esc + "[0;2mn it" + Esc + "[0m", "❯\u00a0run it")]
    [InlineData(Mark + Esc + "[7mr" + Esc + "[0;2mun it" + Esc + "[0m\n  typed second row", "❯\u00a0run it\n  typed second row")]
    public void A_drawn_cursor_never_hides_what_is_typed(string box, string expected) =>
        Assert.Equal(Plain(expected), StyledCapture.Plain(Styled(box)));

    [Fact, Trait("Lane", "unit")]
    public void Dim_text_outside_the_box_stays()
    {
        var capture = $"{Esc}[2mthinking about it{Esc}[0m\n" + Styled(Mark);

        Assert.Equal("thinking about it\n" + Plain("❯\u00a0"), StyledCapture.Plain(capture));
    }

    // A menu or an echoed prompt starts with the mark too. Only a box with both its rules is an input box.
    [Theory, Trait("Lane", "unit")]
    [InlineData("❯ " + Esc + "[2man earlier prompt" + Esc + "[0m\nmore\n", "❯ an earlier prompt\nmore\n")]
    [InlineData(Rule + "\n❯ " + Esc + "[2mcut off by the pane" + Esc + "[0m\n", Rule + "\n❯ cut off by the pane\n")]
    public void A_prompt_mark_without_a_whole_frame_keeps_its_dim_text(string capture, string expected) =>
        Assert.Equal(expected, StyledCapture.Plain(capture));

    [Theory, Trait("Lane", "unit")]
    [InlineData("[2m", true)]
    [InlineData("[2;39m", true)]
    [InlineData("[0;2m", true)]
    [InlineData("[38;5;2;2m", true)]
    [InlineData("[38;2;1;2;3;2m", true)]
    [InlineData("[38;5;2m", false)]
    [InlineData("[48;5;2m", false)]
    [InlineData("[38;2;2;2;2m", false)]
    [InlineData("[38:5:2m", false)]
    [InlineData("[4:2m", false)]
    [InlineData("[2m" + Esc + "[22m", false)]
    [InlineData("[2m" + Esc + "[0m", false)]
    [InlineData("[2m" + Esc + "[m", false)]
    [InlineData("[2m" + Esc + "[0;39m", false)]
    [InlineData("[2m" + Esc + "[39m", true)]
    [InlineData("[2J", false)]
    [InlineData("[>4;2m", false)]
    public void Only_SGR_2_is_dim_and_only_22_and_0_end_it(string sequence, bool dim) =>
        Assert.Equal(Plain(dim ? "❯\u00a0" : "❯\u00a0text"), StyledCapture.Plain(Styled(Mark + Esc + sequence + "text" + Esc + "[0m")));

    [Theory, Trait("Lane", "unit")]
    [InlineData("a" + Esc + "]8;;http://x.test" + Esc + "\\link" + Esc + "]8;;" + Esc + "\\b", "alinkb")]
    [InlineData("a" + Esc + "]0;title\u0007b", "ab")]
    [InlineData("a" + Esc + "(0b" + Esc + "=c", "abc")]
    [InlineData("a\u000eb\u000fc", "abc")]
    [InlineData("a" + Esc + "]8;;never ended\nb", "a\nb")]
    [InlineData("a" + Esc, "a")]
    [InlineData("a" + Esc + "[2", "a")]
    public void Sequences_that_are_not_SGR_are_dropped_and_the_text_around_them_stays(string capture, string expected) =>
        Assert.Equal(expected, StyledCapture.Plain(capture));

    // With -e tmux can keep the spaces at the end of a coloured row, which it drops without it.
    [Fact, Trait("Lane", "unit")]
    public void Spaces_at_the_end_of_a_row_are_dropped_as_tmux_does_without_styles() =>
        Assert.Equal("a\nb\n", StyledCapture.Plain($"{Esc}[44ma  {Esc}[0m\nb\n"));
}
