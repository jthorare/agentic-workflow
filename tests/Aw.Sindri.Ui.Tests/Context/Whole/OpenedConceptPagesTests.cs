using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Context.Concepts;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>An opened concept shows its member list (#3674) and still reaches its Pages and actions section; its suggested pages count as seen only once that section showed them (#4274, pages spec §3.4, §3.5).</summary>
[Lane(TestLane.Unit)]
public sealed class OpenedConceptPagesTests
{
    private const string Billing = "concept:billing";
    private const string Week = "surface:screen/week";
    private const string Availability = "surface:screen/availability";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The concept's member list as the server answers a concept open: the list's counts, and the concept's pages (time-off set by a person, week and availability suggested).
    private static WholeMapView List(string tab) =>
        PagesSectionTests.Scheduling() with { ConceptList = new WholeConceptList(tab, 1, 1, 10, 6, 3, 1) };

    private static void Rebuild(FakeSindriApi api, params string[] keys) =>
        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing") with { SuggestedPages = keys }]));

    // The card knew the week page; a rebuild then suggests availability too, so the card says "1 new suggested page". Then the owner opens the concept: its member list is on the stage.
    private static FakeSindriApi NewApi() => new()
    {
        WholeMapAnswer = query => query.Concept is null
            ? ContextAnswers.WholeMap(query)
            : new RouteAnswer(System.Net.HttpStatusCode.OK, JsonSerializer.Serialize(List(query.ConceptTab ?? "all"), SindriApiClient.Json)),
    };

    private static async Task<(ContextPageViewModel Page, Preferences Prefs)> Opened(FakeSindriApi? served = null)
    {
        var api = served ?? NewApi();
        Rebuild(api, Week);
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);
        Rebuild(api, Week, Availability);
        await page.ReadMapTop(Token);
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);

        await page.OpenConcept(Billing, Token);
        Expect.True(page.Whole.IsConceptList, "the opened concept shows its member list");
        return (page, prefs);
    }

    private static async Task<IReadOnlyList<string>> Seen(Preferences prefs) =>
        [.. (await prefs.Load(Token)).SeenPages.Values.SelectMany(static keys => keys)];

    [Fact]
    public async Task Opening_a_concept_on_its_member_list_leaves_its_suggested_pages_unseen()
    {
        var (page, prefs) = await Opened();

        var seen = await Seen(prefs);
        Expect.True(!seen.Contains(Availability, StringComparer.Ordinal), "the Pages section never showed, yet the seen store holds: " + string.Join(", ", seen));
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);
    }

    [Fact]
    public async Task An_opened_concept_has_a_Pages_tab()
    {
        var (page, _) = await Opened();

        var keys = page.Whole.ConceptTabs.Select(static t => t.Key).ToList();
        Expect.True(keys.Contains("pages", StringComparer.Ordinal), "the Pages tab is missing: " + string.Join(", ", keys));
    }

    [Fact]
    public async Task The_Pages_tab_shows_the_section_and_marks_its_suggested_pages_seen()
    {
        var (page, prefs) = await Opened();

        page.Whole.ChooseTab("pages");
        for (var turn = 0; turn < 50 && !(await Seen(prefs)).Contains(Availability, StringComparer.Ordinal); turn++)
        {
            await Task.Yield();   // the page may read the concept again and write the seen store on later turns
        }

        Expect.True(page.Whole.ShowPages, "the Pages and actions section does not show after the Pages tab was chosen");
        Expect.Sequence(["Time-off request", "Schedule week", "Availability"], page.Whole.Pages.Rows.Select(static r => r.Name));
        Expect.True((await Seen(prefs)).Contains(Availability, StringComparer.Ordinal), "the section showed Availability, yet the seen store does not hold it");
        Expect.True(!page.Concepts.Find(Billing)!.HasNewSuggested, "the card still says: " + page.Concepts.Find(Billing)!.NewSuggestedText);
    }

    [Fact]
    public async Task The_Pages_tab_asks_for_the_pages_only_answer()
    {
        var api = NewApi();
        var (page, _) = await Opened(api);

        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        var asked = api.WholeMapAsked[^1];
        Expect.Equal((Billing, "pages"), (asked.Concept, asked.ConceptTab));
    }
}
