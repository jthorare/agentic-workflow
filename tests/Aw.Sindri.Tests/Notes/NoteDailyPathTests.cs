using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NoteDailyPathTests
{
    private static readonly DateOnly _day = new(2026, 11, 2);

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, null, "2026-11-02.md")]
    [InlineData("daily", null, "daily/2026-11-02.md")]
    [InlineData("/daily/", null, "daily/2026-11-02.md")]
    [InlineData("daily", "yyyy/MM/dd", "daily/2026/11/02.md")]
    [InlineData(null, "dd-MM-yyyy", "02-11-2026.md")]
    public void The_path_follows_the_folder_and_the_format(string? folder, string? format, string expected)
    {
        var path = NoteDailyPath.Relative(folder, format, _day);

        Assert.True(path == expected, $"path was '{path}', wanted '{expected}' (Part of #3034)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("..", null)]
    [InlineData("a/../b", null)]
    [InlineData("a\\b", null)]
    [InlineData(null, "../yyyy")]
    [InlineData(null, "yyyy\\MM")]
    [InlineData("a\0b", null)]
    public void A_folder_or_format_that_escapes_the_vault_gives_no_path(string? folder, string? format)
    {
        Assert.True(
            NoteDailyPath.Relative(folder, format, _day) is null,
            $"'{folder}' and '{format}' were accepted (Part of #3034)");
    }
}
