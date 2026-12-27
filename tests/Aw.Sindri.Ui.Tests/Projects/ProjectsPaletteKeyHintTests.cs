using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page's footer names the palette's key of the system it runs on: ⌘K on macOS, Ctrl+K elsewhere. #6746.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsPaletteKeyHintTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, "⌘K")]
    [InlineData(false, "Ctrl+K")]
    public async Task The_footer_names_the_systems_palette_key_with_rows_and_in_an_empty_view(bool macOS, string key)
    {
        var page = _f.Page(macOS: macOS);
        Assert.Equal(["j/k", "Enter", "/", "o", "b", "1-4", key], page.KeyHints.Select(h => h.Key), StringComparer.Ordinal);   // before the first read

        page.SetShown(shown: true);
        await page.Refresh(ProjectsFixture.Url, Token);
        Assert.Equal(["j/k", "Enter", "/", "o", "b", "1-4", key], page.KeyHints.Select(h => h.Key), StringComparer.Ordinal);

        page.SetView(ProjectView.NeedsMe);   // the golden has no project that needs the owner
        Assert.Equal((true, key + " palette"), (page.IsViewEmpty, page.KeyHints[^1].Name));
        Assert.Equal(["/", "1-4", key], page.KeyHints.Select(h => h.Key), StringComparer.Ordinal);
    }
}
