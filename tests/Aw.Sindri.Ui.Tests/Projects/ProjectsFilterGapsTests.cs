using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Projects type-to-filter gaps (#2965): state and Linear key matching, auto-opening folds with matches, Down to first match, and Esc returning focus.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsFilterGapsTests
{
    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static List<string> Rows(ProjectsPageViewModel page) => [.. page.Groups.Where(g => g.IsExpanded).SelectMany(g => g.Cards).Select(c => c.Name)];

    [Fact]
    public async Task Search_matches_project_state_and_linked_Linear_key_without_marking_note_match()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);

        page.SearchText = "paused";

        var byState = Assert.Single(page.Groups[0].Cards);
        Assert.Equal(("Mobile app", false), (byState.Name, byState.MatchedInNote));

        page.SearchText = "000000000001";

        Assert.Equal(["Checkout rewrite"], Rows(page), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_fold_with_matches_opens_while_filtering_and_restores_when_cleared()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        Assert.Equal((false, false), (page.Finished.IsOpen, page.Hidden.IsOpen));

        page.SearchText = "relaunch";

        Assert.Equal((true, false, false), (page.Finished.IsOpen, page.Hidden.IsOpen, page.IsSearchEmpty));
        Assert.Equal(["Search relaunch"], page.Finished.Cards.Select(c => c.Name), StringComparer.Ordinal);

        page.SearchText = "billing";

        Assert.Equal((true, false), (page.Hidden.IsOpen, page.IsSearchEmpty));
        Assert.Equal(["Billing cleanup"], page.Hidden.Cards.Select(c => c.Name), StringComparer.Ordinal);

        Assert.True(page.ClearSearch());
        Assert.Equal((false, false), (page.Finished.IsOpen, page.Hidden.IsOpen));
    }

    [Fact]
    public async Task Down_from_search_focuses_the_first_matching_row_even_when_another_row_was_selected()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        var first = page.Groups[0].Cards[0].Id;
        var second = page.Groups[0].Cards[1].Id;
        Assert.True(page.Select(second));

        Assert.True(page.FocusFirstMatch());

        Assert.Equal(first, page.SelectedId);
        Assert.Equal((ProjectFocus.Card, first), (Assert.Single(focused).Target, focused[0].CardId));
    }

    [Fact]
    public async Task Esc_clears_search_first_and_then_returns_focus_to_the_selected_row()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);
        var chosen = page.Groups[0].Cards[1].Id;
        Assert.True(page.Select(chosen));
        page.SearchText = "kitchen";

        Assert.True(page.ClearSearch());
        Assert.Empty(focused);
        Assert.False(page.ClearSearch());

        Assert.True(page.LeaveSearch());

        Assert.Equal((ProjectFocus.Card, chosen), (Assert.Single(focused).Target, focused[0].CardId));
    }
}
