using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteAppendTests
{
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly TimeOnly _at = new(14, 32);

    private static string Apply(string text, string line)
    {
        var result = NoteAppend.Apply(text, _day, _at, line);
        Assert.NotNull(result);
        return result.Text;
    }

    [Fact, Trait("Lane", "unit")]
    public void A_plain_line_is_added_with_the_time_stamp()
    {
        var result = NoteAppend.Apply("# 2026-11-12\n\n## Captured\n", _day, _at, "call the vet");

        Assert.NotNull(result);
        Assert.True(result.Line == "- 14:32 call the vet", $"line was '{result.Line}' (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_line_starting_with_a_box_becomes_a_task()
    {
        var result = NoteAppend.Apply("## Captured\n", _day, _at, "[ ] send the invoice");

        Assert.NotNull(result);
        Assert.True(result.Line == "- [ ] 14:32 send the invoice", $"line was '{result.Line}' (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void The_line_goes_to_the_end_of_the_captured_section()
    {
        var text = "# d\n\n## Captured\n\n- 09:00 first\n\n## Notes\n\nkept\n";

        var result = Apply(text, "second");

        Assert.True(
            result == "# d\n\n## Captured\n\n- 09:00 first\n- 14:32 second\n\n## Notes\n\nkept\n",
            $"text was '{result}' (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void An_empty_captured_section_gets_a_blank_line_then_the_entry()
    {
        var result = Apply("## Captured\n", "x");

        Assert.True(result == "## Captured\n\n- 14:32 x\n", $"text was '{result}' (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_missing_heading_is_added_at_the_end()
    {
        var result = Apply("# 2026-11-12\n\ntext\n", "x");

        Assert.True(
            result == "# 2026-11-12\n\ntext\n\n## Captured\n\n- 14:32 x\n",
            $"text was '{result}' (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_missing_file_gets_the_day_title_and_the_heading()
    {
        var result = Apply("", "x");

        Assert.True(
            result == "# 2026-11-12\n\n## Captured\n\n- 14:32 x\n",
            $"text was '{result}' (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void A_file_without_a_final_newline_keeps_its_bytes_before_the_new_line()
    {
        var result = Apply("## Captured\n\n- 09:00 a", "b");

        Assert.True(result == "## Captured\n\n- 09:00 a\n- 14:32 b", $"text was '{result}' (Part of #3034)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("[ ]")]
    [InlineData("[ ]   ")]
    [InlineData("one\ntwo")]
    public void A_line_with_no_text_or_with_several_lines_adds_nothing(string line)
    {
        Assert.True(
            NoteAppend.Apply("## Captured\n", _day, _at, line) is null,
            $"'{line}' was accepted (Part of #3034)");
    }

    [Fact, Trait("Lane", "unit")]
    public void Spaces_around_the_line_are_trimmed()
    {
        var result = NoteAppend.Apply("## Captured\n", _day, _at, "  hi  ");

        Assert.NotNull(result);
        Assert.True(result.Line == "- 14:32 hi", $"line was '{result.Line}' (Part of #3034)");
    }
}
