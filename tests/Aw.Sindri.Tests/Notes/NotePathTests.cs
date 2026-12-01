using Aw.Sindri.Core.Notes;

namespace Aw.Sindri.Tests.Notes;

public sealed class NotePathTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("a/b.md", "a/b.md")]
    [InlineData("Daily/2026-11-12.md", "Daily/2026-11-12.md")]
    [InlineData("daily/", "daily")]
    [InlineData("", "")]
    [InlineData("A/B.md", "A/B.md")]
    public void A_plain_relative_path_is_kept_without_a_trailing_slash(string path, string expected)
    {
        var normal = NotePath.Normalize(path);

        Assert.True(normal == expected, $"'{path}' gave '{normal}', wanted '{expected}' (Part of #3035)");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("../x.md")]
    [InlineData("a/../b.md")]
    [InlineData("a/./b.md")]
    [InlineData("./a.md")]
    [InlineData("/etc/passwd")]
    [InlineData("a//b.md")]
    [InlineData("a\\b.md")]
    [InlineData("a\0b.md")]
    [InlineData("C:/x.md")]
    [InlineData("c:x.md")]
    public void A_path_that_leaves_the_vault_or_is_not_plain_gives_null(string path)
    {
        Assert.True(NotePath.Normalize(path) is null, $"'{path}' was accepted (Part of #3035)");
    }
}
