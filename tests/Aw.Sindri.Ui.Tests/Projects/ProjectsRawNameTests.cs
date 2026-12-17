using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page draws a name plain (#5317) but sorts and searches the name as served, so what a row draws never changes where it sits or what finds it.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsRawNameTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static List<string> Names(ProjectsPageViewModel page) => [.. page.Groups.SelectMany(g => g.Cards).Select(c => c.Name)];

    // The mixed golden with Kitchen renamed.
    private async Task<ProjectsPageViewModel> ShownWithKitchenAs(string name)
    {
        var list = ProjectsFixture.Golden("mixed");
        list["projects"]![1]!["name"] = name;
        _f.Serve(list);
        return await _f.Shown(Token, ProjectGrouping.None);
    }

    [Fact]
    public async Task Sorting_by_name_uses_the_served_name()
    {
        var page = await ShownWithKitchenAs("\u202EAardvark");

        page.SetSort(ProjectSort.Name);

        Assert.Equal(["Checkout rewrite", "Mobile app", "Aardvark"], Names(page), StringComparer.Ordinal);   // the served name starts with U+202E, after every letter
    }

    [Fact]
    public async Task Search_looks_at_the_served_name()
    {
        var page = await ShownWithKitchenAs("Kit\u202Echen");

        page.SearchText = "kit\u202Echen";

        Assert.Equal(["Kitchen"], Names(page), StringComparer.Ordinal);
    }
}
