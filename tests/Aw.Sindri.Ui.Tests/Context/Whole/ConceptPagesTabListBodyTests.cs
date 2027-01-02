using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// One flag says whether the list's body shows under the tab row (#4651): off while the Pages tab of an opened concept is chosen, on for every other list.
/// And the detail of an action row joins its parts so a wrapped line never starts with a separator.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptPagesTabListBodyTests
{
    private const string PagesTab = "pages";

    private static WholeMapViewModel Map() => new(() => TimeZoneInfo.Utc);

    // An opened concept on its member list; the answer names three pages, so the Pages tab can be chosen.
    private static WholeMapViewModel Concept()
    {
        var map = Map();
        map.EnterConcept("Self scheduling", "concept:scheduling");
        map.Show(PagesSectionTests.Scheduling() with { ConceptList = new WholeConceptList("all", 1, 1, 10, 6, 3, 1) });
        return map;
    }

    [Fact]
    public void The_list_body_shows_on_an_opened_concepts_list()
    {
        var map = Concept();

        Expect.Equal((true, true, false), (map.IsConceptList, map.ShowListBody, map.ShowPages));
    }

    [Fact]
    public void The_Pages_tab_hides_the_list_body_and_a_list_tab_brings_it_back()
    {
        var map = Concept();

        map.ChooseTab(PagesTab);
        Expect.Equal((false, true, true), (map.ShowListBody, map.ShowPages, map.ShowAreaList));

        map.ChooseTab("all");
        Expect.Equal((true, false, true), (map.ShowListBody, map.ShowPages, map.ShowAreaList));
    }

    [Fact]
    public void Each_press_that_changes_the_Pages_tab_raises_PropertyChanged_for_the_list_body()
    {
        var map = Concept();
        var changed = new List<string?>();
        map.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        map.ChooseTab(PagesTab);
        var afterPages = changed.Count(static n => string.Equals(n, nameof(WholeMapViewModel.ShowListBody), StringComparison.Ordinal));
        map.ChooseTab("all");
        var afterList = changed.Count(static n => string.Equals(n, nameof(WholeMapViewModel.ShowListBody), StringComparison.Ordinal));

        Expect.True(afterPages >= 1, "the Pages tab press raised no change for ShowListBody");
        Expect.True(afterList > afterPages, "the list tab press raised no change for ShowListBody");
    }

    [Fact]
    public void The_bracket_keys_turn_no_page_while_the_Pages_tab_is_chosen()
    {
        var map = Map();
        map.EnterConcept("Self scheduling", "concept:scheduling");
        map.Show(PagesSectionTests.Scheduling() with { ConceptList = new WholeConceptList("all", 1, 3, 120, 100, 15, 5) });
        var asked = new List<(string Tab, int Page)>();
        map.ConceptListRequested += (_, e) => asked.Add(e.Value);

        map.ChooseTab(PagesTab);
        var own = map.PageKey(next: true);

        Expect.True(own, "the key is still the stage's own");
        Expect.Equal(0, asked.Count);
    }

    [Fact]
    public void The_list_body_shows_on_an_opened_areas_list()
    {
        var draft = WholeMapLayoutTests.Draft("area-open");
        var key = draft.Area!.Key;
        var rows = Enumerable.Range(0, 50).Select(i => new WholeNode(string.Create(CultureInfo.InvariantCulture, $"surface:screen/s{i:000}"), string.Create(CultureInfo.InvariantCulture, $"Screen {i:000}"), "surface", key, [], "trusted", "deterministic", 1, Confirmed: false)).ToList();
        var map = Map();
        map.Show(WholeMapLayoutTests.Draft("areas-over-budget"));

        map.ShowArea(draft with { Nodes = rows, Edges = [], Area = draft.Area with { Counts = draft.Area.Counts with { Nodes = 50 } } });

        Expect.Equal((true, true), (map.ShowAreaList, map.ShowListBody));
    }

    [Fact]
    public void The_list_body_shows_on_a_search_list()
    {
        var map = Map();
        map.Show(WholeMapLayoutTests.Draft("areas-over-budget"));

        map.ShowSearchList([new MapSearchHit("code:src/F000.cs", "code", "F000.cs", "feature:billing")]);

        Expect.Equal((true, true, true), (map.IsSearchList, map.ShowAreaList, map.ShowListBody));
    }

    [Fact]
    public void No_detail_of_an_action_row_can_break_before_a_separator()
    {
        var map = Concept();
        map.ChooseTab(PagesTab);
        map.ShowConceptPages(PagesSectionTests.Scheduling());
        List<PageActionRowViewModel> actions = [.. map.Pages.Rows.SelectMany(static r => r.Actions)];
        Expect.True(actions.Count >= 4, "setup: the section lists the four actions of the three pages");

        // A line can break at a plain space only: none stands before a dot, so every break comes after a separator.
        List<string> bad = [.. actions.Where(static a => a.Detail.Contains(" ·", StringComparison.Ordinal)).Select(static a => a.Detail)];

        Expect.True(bad.Count == 0, "a detail can break before a separator: " + string.Join(" | ", bad));
        Expect.True(actions.TrueForAll(static a => a.Detail.Contains(" · ", StringComparison.Ordinal)), "every detail joins its parts with a no-break space, the dot, a space");
        Expect.True(actions.TrueForAll(static a => !a.RowName.Contains(' ', StringComparison.Ordinal)), "the accessible name reads with plain spaces, as before");
    }
}
