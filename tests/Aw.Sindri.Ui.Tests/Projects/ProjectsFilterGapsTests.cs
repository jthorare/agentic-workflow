using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Projects type-to-filter gaps (#2965): state and Linear key matching, auto-opening folds with matches, Down to first match, and Esc returning focus.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsFilterGapsTests
{
    private static readonly string[] _idPrefixes = ["project", "linear:project/", "prj_00000000"];   // not "lin": the hidden "Billing cleanup" holds it in its name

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

        page.SearchText = "4000";   // inside every Linear id, which no row shows

        Assert.Empty(Rows(page));

        foreach (var prefix in _idPrefixes)
        {
            page.SearchText = prefix;
            Assert.Empty(Rows(page));
            Assert.True(page.IsSearchEmpty);
        }

        Assert.Contains("state", page.SearchEmptyBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Linear key", page.SearchEmptyBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_fold_toggled_during_search_stays_as_toggled_across_reads_and_after_clear()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        page.SearchText = "relaunch";
        Assert.True(page.Finished.IsOpen);

        page.Finished.Toggle();
        Assert.False(page.Finished.IsOpen);

        await page.Refresh(ProjectsFixture.Url, Token);
        Assert.False(page.Finished.IsOpen);

        Assert.True(page.ClearSearch());
        Assert.False(page.Finished.IsOpen);

        page.Finished.Toggle();
        Assert.True(page.Finished.IsOpen);

        page.SearchText = "relaunch";
        page.Finished.Toggle();
        Assert.False(page.Finished.IsOpen);

        Assert.True(page.ClearSearch());
        Assert.False(page.Finished.IsOpen);

        page.SearchText = "relaunch";
        page.Finished.Toggle();
        Assert.False(page.Finished.IsOpen);

        page.SearchText = "search";
        Assert.True(page.Finished.IsOpen);

        Assert.True(page.ClearSearch());
        Assert.False(page.Finished.IsOpen);
    }

    [Fact]
    public async Task A_fold_with_matches_opens_while_filtering_and_restores_when_cleared()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        Assert.Equal((false, false), (page.Finished.IsOpen, page.Hidden.IsOpen));

        page.SearchText = "relaunch";

        Assert.Equal((true, false, false, true, "1 of 5"), (page.Finished.IsOpen, page.Hidden.IsOpen, page.IsSearchEmpty, page.HasRows, page.SearchCount));
        Assert.Contains(page.KeyHints, h => string.Equals(h.Key, "j/k", StringComparison.Ordinal));
        Assert.Equal(["Search relaunch"], page.Finished.Cards.Select(c => c.Name), StringComparer.Ordinal);

        page.SearchText = "billing";

        Assert.Equal((true, false, true, "1 of 5"), (page.Hidden.IsOpen, page.IsSearchEmpty, page.HasRows, page.SearchCount));
        Assert.Equal(["Billing cleanup"], page.Hidden.Cards.Select(c => c.Name), StringComparer.Ordinal);

        Assert.True(page.ClearSearch());
        Assert.Equal((false, false), (page.Finished.IsOpen, page.Hidden.IsOpen));
    }

    [Fact]
    public async Task A_fold_row_matched_only_by_its_note_sets_MatchedInNote()
    {
        var list = ProjectsFixture.Golden("mixed");
        list["finished"]![0]!["notes"] = "Waiting on legal";   // why: the mixed golden holds a finished card
        _f.Serve(list);
        var page = await _f.Shown(Token, ProjectGrouping.None);

        page.SearchText = "legal";

        var row = Assert.Single(page.Finished.Cards);
        Assert.Equal((true, true, "1 of 5"), (page.Finished.IsOpen, row.MatchedInNote, page.SearchCount));
    }

    [Fact]
    public async Task Esc_leaves_search_only_on_active_Projects_list_without_an_open_sheet()
    {
        var page = await _f.Shown(Token, ProjectGrouping.None);
        var focused = new List<ProjectFocusEventArgs>();
        page.FocusRequested += (_, e) => focused.Add(e);

        page.IsSheetOpen = true;
        Assert.False(page.LeaveSearch());
        page.IsSheetOpen = false;

        page.SetView(ProjectView.Triage);
        Assert.False(page.LeaveSearch());
        page.SetView(ProjectView.All);

        page.SetShown(shown: false);
        Assert.False(page.LeaveSearch());
        Assert.Empty(focused);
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
