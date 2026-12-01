using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Context.Concepts;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// The class behind #4274: suggested pages count as seen only by the path that shows the Pages and actions section, and an opened concept always reaches that section.
/// Every way a concept is read without the section (the card's click, another tab, a page turn, a reread) leaves the seen store and the card alone; the Pages tab shows the section,
/// reads the concept's own map for it and writes the store.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class OpenedConceptSeenTests
{
    private const string Billing = "concept:billing";
    private const string Week = "surface:screen/week";
    private const string Availability = "surface:screen/availability";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The concept's member list as the server answers it: three pages of code rows, and the keys of the concept's pages; the page nodes and their actions are not in a list answer.
    private static WholeMapView List(string tab, int page, bool pages)
    {
        var map = PagesSectionTests.Scheduling();
        return map with
        {
            Nodes = [.. (map.Nodes ?? []).Where(static n => n.Kind == "code")],
            Edges = [],
            ConceptList = new WholeConceptList(tab, page, 3, 10, 6, 3, 1),
            Pages = pages ? map.Pages : [],
        };
    }

    private static RouteAnswer Json(WholeMapView view) => new(HttpStatusCode.OK, JsonSerializer.Serialize(view, SindriApiClient.Json));

    // A tab asks for the list; the concept asked without a tab is its own map, which holds the pages and their actions (time-off set by a person, week and availability suggested).
    private static RouteAnswer Answer(WholeMapQuery query, bool pages) =>
        query.Concept is null ? ContextAnswers.WholeMap(query)
        : (query.ConceptTab is null || string.Equals(query.ConceptTab, "pages", StringComparison.Ordinal)) ? Json(PagesSectionTests.Scheduling())
        : Json(List(query.ConceptTab!, query.Page, pages));

    private static void Rebuild(FakeSindriApi api, params string[] keys) =>
        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing") with { SuggestedPages = keys }]));

    // The card knew the week page; a rebuild then suggests availability too, so the card says "1 new suggested page". Then the owner opens the concept: its member list is on the stage.
    private static async Task<(ContextPageViewModel Page, Preferences Prefs, FakeSindriApi Api)> Opened(bool pages = true)
    {
        var api = new FakeSindriApi { WholeMapAnswer = query => Answer(query, pages) };
        Rebuild(api, Week);
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);
        Rebuild(api, Week, Availability);
        await page.ReadMapTop(Token);
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);

        await page.OpenConcept(Billing, Token);
        Expect.True(page.Whole.IsConceptList, "the opened concept shows its member list");
        return (page, prefs, api);
    }

    private static async Task<IReadOnlyList<string>> Seen(Preferences prefs) =>
        [.. (await prefs.Load(Token)).SeenPages.Values.SelectMany(static keys => keys)];

    // The reads of the concept's own map (no tab): only the Pages tab's section asks for it.
    private static int PagesReads(FakeSindriApi api) => api.WholeMapAsked.Count(static q => q.Concept is not null && q.ConceptTab is null);

    private static async Task ExpectUnseen(ContextPageViewModel page, Preferences prefs, string after)
    {
        await page.SeenWritten;
        var seen = await Seen(prefs);
        Expect.True(!seen.Contains(Availability, StringComparer.Ordinal), after + ", the section never showed, yet the seen store holds: " + string.Join(", ", seen));
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);
        Expect.True(!page.Whole.ShowPages, after + ", the section shows though the Pages tab was not chosen");
    }

    [Fact]
    public async Task The_cards_click_leaves_the_suggested_pages_unseen()
    {
        var (page, prefs, api) = await Opened();

        await ExpectUnseen(page, prefs, "after the card's click");
        Expect.Equal(0, PagesReads(api));
    }

    [Fact]
    public async Task Another_tab_of_the_list_leaves_the_suggested_pages_unseen()
    {
        var (page, prefs, _) = await Opened();

        await page.OpenConceptList("code", 1, Token);

        Expect.Equal("code", page.Whole.ConceptTab);
        await ExpectUnseen(page, prefs, "after the Code tab");
    }

    [Fact]
    public async Task A_page_turn_of_the_list_leaves_the_suggested_pages_unseen()
    {
        var (page, prefs, _) = await Opened();

        await page.OpenConceptList("all", 2, Token);

        Expect.Equal(2, page.Whole.ConceptPage);
        await ExpectUnseen(page, prefs, "after a page turn");
    }

    [Fact]
    public async Task A_reread_of_the_concept_leaves_the_suggested_pages_unseen()
    {
        var (page, prefs, _) = await Opened();

        await page.ReadWhole(Token);

        await ExpectUnseen(page, prefs, "after a reread");
    }

    [Fact]
    public async Task The_Pages_tab_is_the_fifth_and_carries_the_count_of_the_concepts_pages()
    {
        var (page, _, _) = await Opened();

        Expect.Sequence(["all", "code", "feature", "record", "pages"], page.Whole.ConceptTabs.Select(static t => t.Key));
        Expect.Equal(("Pages 3", true, false), (page.Whole.ConceptTabs[4].Text, page.Whole.ConceptTabs[4].CanChoose, page.Whole.ConceptTabs[4].IsSelected));
    }

    [Fact]
    public async Task The_Pages_tab_reads_the_concepts_own_map_shows_the_section_and_writes_the_seen_store()
    {
        var (page, prefs, api) = await Opened();

        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        Expect.True(page.Whole.ShowPages, "the section does not show after the Pages tab was chosen");
        Expect.True(page.Whole.IsConceptList, "the member list left the stage");
        Expect.Sequence(["pages"], page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key));
        Expect.Sequence(["Time-off request", "Schedule week", "Availability"], page.Whole.Pages.Rows.Select(static r => r.Name));
        Expect.Equal(1, PagesReads(api));
        var seen = await Seen(prefs);
        Expect.True(seen.Contains(Week, StringComparer.Ordinal) && seen.Contains(Availability, StringComparer.Ordinal), "the section showed both suggested pages, the seen store holds: " + string.Join(", ", seen));
        Expect.True(!page.Concepts.Find(Billing)!.HasNewSuggested, "the card still says: " + page.Concepts.Find(Billing)!.NewSuggestedText);
    }

    [Fact]
    public async Task A_page_turn_under_the_Pages_tab_keeps_the_section_and_reads_no_pages_again()
    {
        var (page, _, api) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        await page.OpenConceptList("all", 2, Token);
        await page.ConceptPagesRead;

        Expect.Equal((true, 2, 1), (page.Whole.ShowPages, page.Whole.ConceptPage, PagesReads(api)));
        Expect.Sequence(["Time-off request", "Schedule week", "Availability"], page.Whole.Pages.Rows.Select(static r => r.Name));
    }

    [Fact]
    public async Task A_reread_under_the_Pages_tab_reads_the_pages_again_and_keeps_the_section()
    {
        var (page, _, api) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        await page.ReadWhole(Token);
        await page.ConceptPagesRead;

        Expect.Equal((true, 2, false), (page.Whole.ShowPages, PagesReads(api), page.Whole.Pages.IsLoading));
        Expect.Sequence(["Time-off request", "Schedule week", "Availability"], page.Whole.Pages.Rows.Select(static r => r.Name));
    }

    [Fact]
    public async Task The_lists_own_tab_after_the_Pages_tab_hides_the_section_and_asks_for_no_list()
    {
        var (page, _, api) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        var asked = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");

        Expect.True(!page.Whole.ShowPages, "the section still shows after the All tab was chosen");
        Expect.Sequence(["all"], page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key));
        Expect.Equal(asked, api.WholeMapAsked.Count);
    }

    [Fact]
    public async Task Another_tab_after_the_Pages_tab_hides_the_section_and_asks_for_that_list()
    {
        var (page, _, _) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        var asked = new List<(string Tab, int Page)>();
        page.Whole.ConceptListRequested += (_, e) => asked.Add(e.Value);

        page.Whole.ChooseTab("code");

        Expect.True(!page.Whole.ShowPages, "the section still shows after the Code tab was chosen");
        Expect.Sequence([("code", 1)], asked);
    }

    [Fact]
    public async Task Leaving_the_concept_and_opening_it_again_starts_on_the_list_without_the_section()
    {
        var (page, _, _) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        page.CloseConcept();
        await page.OpenConcept(Billing, Token);

        Expect.Equal((true, false), (page.Whole.IsConceptList, page.Whole.ShowPages));
        Expect.Sequence(["all"], page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key));
    }

    [Fact]
    public async Task A_concept_with_no_pages_has_a_Pages_tab_that_cannot_be_chosen()
    {
        var (page, prefs, api) = await Opened(pages: false);

        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        Expect.Equal(("Pages 0", false), (page.Whole.ConceptTabs[4].Text, page.Whole.ConceptTabs[4].CanChoose));
        Expect.Equal(0, PagesReads(api));
        await ExpectUnseen(page, prefs, "after a Pages tab that holds nothing was pressed");
    }

    [Fact]
    public async Task A_failed_read_for_the_Pages_tab_is_the_sections_failure_line_and_writes_nothing()
    {
        var (page, prefs, api) = await Opened();
        api.WholeMapAnswer = query => query.Concept is not null && string.Equals(query.ConceptTab, "pages", StringComparison.Ordinal)
            ? RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-CONTEXT-999", "The map could not be read.")
            : Answer(query, pages: true);

        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        Expect.Equal((true, true), (page.Whole.ShowPages, page.Whole.Pages.IsFailed));
        var seen = await Seen(prefs);
        Expect.True(!seen.Contains(Availability, StringComparer.Ordinal), "the section showed a failure line, yet the seen store holds: " + string.Join(", ", seen));
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);

        api.WholeMapAnswer = query => Answer(query, pages: true);
        page.Whole.RetryPages();
        await page.ConceptPagesRead;

        Expect.Sequence(["Time-off request", "Schedule week", "Availability"], page.Whole.Pages.Rows.Select(static r => r.Name));
        Expect.True((await Seen(prefs)).Contains(Availability, StringComparer.Ordinal), "Try again listed the pages, yet the seen store does not hold Availability");
    }
}
