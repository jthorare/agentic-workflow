using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteDailyTemplateTests
{
    private static readonly DateOnly _day = new(2026, 11, 12);
    private static readonly TimeOnly _time = new(9, 12);

    [Theory, Trait("Lane", "unit")]
    [InlineData(null)]
    [InlineData("  \n")]
    public void No_template_gives_the_built_in_page(string? template)
    {
        var text = NoteDailyTemplate.Render(template, "2026-11-12", _day, _time);

        Assert.True(text == "## Today\n\n## Captured\n", $"text was '{text}' (Part of #3035)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("# {{title}}\n", "# 2026-11-12\n")]
    [InlineData("{{date:YYYY-MM-DD}} at {{time}}", "2026-11-12 at 09:12")]
    [InlineData("{{date:dddd, D MMMM}}", "Thursday, 12 November")]
    [InlineData("{{date:[Week of] D MMM}}", "Week of 12 Nov")]
    [InlineData("{{unknown}} {{date}}", "{{unknown}} {{date}}")]
    public void Variables_are_filled_as_Obsidian_spells_them(string template, string expected)
    {
        var text = NoteDailyTemplate.Render(template, "2026-11-12", _day, _time);

        Assert.True(text == expected, $"text was '{text}', wanted '{expected}' (Part of #3035)");
    }
}
