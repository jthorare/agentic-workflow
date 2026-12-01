using Aw.Kernel.Testing;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The banner over the rows takes its look from the served tone, never from the sentence's wording (#4588): a note is neutral, an error or a missing tone is red.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsEmptyToneTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ViewModels.Projects.ProjectsPageViewModel> ShownWith(string? tone)
    {
        var list = Golden("mixed");
        list["empty"] = "Linear is still syncing. Projects you lead show up when it's done.";
        list["emptyCode"] = null;
        list["emptyTone"] = tone;
        _f.Serve(list);
        return await _f.Shown(Token);
    }

    [Fact]
    public async Task A_note_tone_makes_the_banner_a_note()
    {
        var page = await ShownWith("note");

        Assert.Equal((true, true), (page.IsBanner, page.BannerIsNote));
    }

    [Fact]
    public async Task An_error_tone_keeps_the_red_banner()
    {
        var page = await ShownWith("error");

        Assert.Equal((true, false), (page.IsBanner, page.BannerIsNote));
    }

    [Fact]
    public async Task A_missing_tone_keeps_the_red_banner()
    {
        var page = await ShownWith(tone: null);

        Assert.Equal((true, false), (page.IsBanner, page.BannerIsNote));
    }

    [Fact]
    public async Task An_unknown_tone_keeps_the_red_banner()
    {
        var page = await ShownWith("future-tone");

        Assert.Equal((true, false), (page.IsBanner, page.BannerIsNote));
    }
}
