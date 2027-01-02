using System.Net;
using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Context.Whole;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>Pages spec §3.5: a concept card says how many suggested pages a rebuild found that the owner has not opened, until they open the section.</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptNewSuggestedPagesTests
{
    private const string Billing = "concept:billing";
    private const string Payroll = "concept:payroll";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // A concept open answers the concept's member list (#3674), which names its pages; the same answer serves the Pages tab's read of the concept's own map.
    private static RouteAnswer ConceptAnswer() =>
        new(HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(PagesSectionTests.Scheduling() with { ConceptList = new WholeConceptList("all", 1, 1, 10, 6, 3, 1) }, SindriApiClient.Json)));

    private static FakeSindriApi Serving(params string[]? keys)
    {
        var api = new FakeSindriApi { WholeMapAnswer = query => query.Concept is null ? ContextAnswers.WholeMap(query) : ConceptAnswer() };
        Rebuild(api, keys);
        return api;
    }

    // The owner opens the concept and its Pages tab: the section shows the pages, which is what counts them as seen (#4274; a concept open alone no longer does).
    private static async Task OpenPagesSection(ContextPageViewModel page)
    {
        await page.OpenConcept(Billing, Token);
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        await page.SeenWritten;
    }

    private static void Rebuild(FakeSindriApi api, params string[]? keys) =>
        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing") with { SuggestedPages = keys }]));

    private static ConceptTileViewModel Card(ContextPageViewModel page) => page.Concepts.Find(Billing)!;

    [Fact]
    public async Task First_read_of_a_concept_sets_the_baseline_and_shows_no_line()
    {
        var page = await ConceptPage.Shown(Serving("p/a", "p/b"), new Preferences(new InMemoryPreferencesStore()));

        Expect.Equal((false, string.Empty), (Card(page).HasNewSuggested, Card(page).NewSuggestedText));
    }

    [Fact]
    public async Task A_rebuild_with_new_suggested_pages_shows_how_many()
    {
        var api = Serving("p/a");
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));

        Rebuild(api, "p/a", "p/b", "p/c");
        await page.ReadMapTop(Token);
        Expect.Equal("2 new suggested pages", Card(page).NewSuggestedText);

        Rebuild(api, "p/a", "p/b");
        await page.ReadMapTop(Token);
        Expect.Equal("1 new suggested page", Card(page).NewSuggestedText);
    }

    [Fact]
    public async Task Opening_the_pages_section_clears_the_line()
    {
        var api = Serving("surface:screen/week");
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);
        Rebuild(api, "surface:screen/week", "surface:screen/availability");
        await page.ReadMapTop(Token);

        await OpenPagesSection(page);
        page.CloseConcept();
        Expect.True(!Card(page).HasNewSuggested);

        await page.ReadMapTop(Token);   // the line stays gone on the next read
        Expect.True(!Card(page).HasNewSuggested);
    }

    [Fact]
    public async Task A_later_rebuild_with_more_pages_starts_the_count_again()
    {
        var api = Serving("surface:screen/week");
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));
        Rebuild(api, "surface:screen/week", "surface:screen/availability");
        await page.ReadMapTop(Token);
        await OpenPagesSection(page);
        page.CloseConcept();

        Rebuild(api, "surface:screen/week", "surface:screen/availability", "surface:screen/time-off");
        await page.ReadMapTop(Token);

        Expect.Equal("1 new suggested page", Card(page).NewSuggestedText);
    }

    [Fact]
    public async Task Keys_that_drop_out_are_pruned_from_the_store()
    {
        var api = Serving("p/a", "p/b");
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);

        Rebuild(api, "p/a", "p/c");
        await page.ReadMapTop(Token);

        var stored = (await prefs.Load(Token)).SeenPages.Values.Single();
        Expect.Sequence(["p/a"], stored);   // p/b left the list; p/c is new and stays unseen until the section is opened
    }

    [Fact]
    public async Task A_server_without_suggestedPages_shows_no_line()
    {
        var api = Serving(keys: null);
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));

        await page.ReadMapTop(Token);

        Expect.True(!Card(page).HasNewSuggested);
    }

    [Fact]
    public async Task A_concept_new_since_the_last_read_shows_all_its_suggested_pages_as_new()
    {
        var api = Serving("p/a");
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));

        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok(
            [AConcepts.Concept(Billing, "Billing") with { SuggestedPages = ["p/a"] }, AConcepts.Concept(Payroll, "Payroll") with { SuggestedPages = ["p/run", "p/approve"] }]));
        await page.ReadMapTop(Token);

        Expect.Equal(("2 new suggested pages", false), (page.Concepts.Find(Payroll)!.NewSuggestedText, Card(page).HasNewSuggested));
    }

    [Fact]
    public async Task A_read_from_a_server_without_suggestedPages_sets_no_baseline()
    {
        var api = Serving(keys: null);   // a serve from before suggestedPages: the app learns nothing about the concept's suggestions
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));

        Rebuild(api, "p/a", "p/b");   // the serve was upgraded: its first read is the baseline
        await page.ReadMapTop(Token);

        Expect.True(!Card(page).HasNewSuggested, Card(page).NewSuggestedText);
    }

    [Fact]
    public async Task Opening_the_pages_section_marks_seen_the_suggested_pages_it_shows()
    {
        var api = Serving("surface:screen/week");   // a newer map: the section lists week and availability as suggested, the card only knew week
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));

        await OpenPagesSection(page);
        page.CloseConcept();
        Rebuild(api, "surface:screen/week", "surface:screen/availability");
        await page.ReadMapTop(Token);

        Expect.True(!Card(page).HasNewSuggested, Card(page).NewSuggestedText);
    }
}
