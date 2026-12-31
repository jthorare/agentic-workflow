using System.Globalization;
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

/// <summary>#4642: opening the Pages section marks seen only the rows it draws; rows past the 20-row fold and card keys the section does not list stay new.</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptNewSuggestedPagesBelowFoldTests
{
    private const string Billing = "concept:billing";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string[] Keys(int count) =>
        [.. Enumerable.Range(1, count).Select(static i => string.Create(CultureInfo.InvariantCulture, $"surface:screen/p{i}"))];

    // The concept's own map lists these suggested pages, in order, as the section draws them.
    private static RouteAnswer ConceptAnswer(string[] sectionKeys)
    {
        var many = PagesSectionTests.Scheduling();
        var pages = sectionKeys.Select(key => many.Nodes![4] with { Key = key, Label = key }).ToList();
        var view = many with { Nodes = [.. many.Nodes!, .. pages], Pages = sectionKeys, ConceptList = new WholeConceptList("all", 1, 1, 10, 6, 3, 1) };
        return new RouteAnswer(HttpStatusCode.OK, Encoding.UTF8.GetString(AwJson.Serialize(view, SindriApiClient.Json)));
    }

    private static FakeSindriApi Serving(string[] sectionKeys, string[] cardKeys)
    {
        var api = new FakeSindriApi { WholeMapAnswer = query => query.Concept is null ? ContextAnswers.WholeMap(query) : ConceptAnswer(sectionKeys) };
        Rebuild(api, cardKeys);
        return api;
    }

    private static void Rebuild(FakeSindriApi api, string[] cardKeys) =>
        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing") with { SuggestedPages = cardKeys }]));

    private static async Task OpenPagesSection(ContextPageViewModel page)
    {
        await page.OpenConcept(Billing, Token);
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        await page.SeenWritten;
    }

    private static ConceptTileViewModel Card(ContextPageViewModel page) => page.Concepts.Find(Billing)!;

    // A concept the owner last read with 20 pages; a rebuild then finds 5 more, so the card says "5 new suggested pages".
    private static async Task<(ContextPageViewModel Page, Preferences Prefs)> FiveNew()
    {
        var api = Serving(Keys(25), Keys(20));
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);
        Rebuild(api, Keys(25));
        await page.ReadMapTop(Token);
        return (page, prefs);
    }

    private static async Task<IReadOnlyList<string>> Stored(Preferences prefs) => (await prefs.Load(Token)).SeenPages.Values.Single();

    [Fact]
    public async Task Opening_the_section_marks_only_the_drawn_rows_and_the_card_keeps_the_rest()
    {
        var (page, prefs) = await FiveNew();
        Expect.Equal("5 new suggested pages", Card(page).NewSuggestedText);

        await OpenPagesSection(page);

        Expect.Equal((20, true), (page.Whole.Pages.Rows.Count, page.Whole.Pages.HasMore));
        Expect.Sequence(Keys(20), await Stored(prefs));
        Expect.Equal("5 new suggested pages", Card(page).NewSuggestedText);
    }

    [Fact]
    public async Task A_card_key_the_section_does_not_list_stays_new()
    {
        var onCardOnly = "surface:screen/only-on-card";
        var api = Serving(Keys(2), Keys(2));
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);
        Rebuild(api, [.. Keys(2), onCardOnly]);
        await page.ReadMapTop(Token);

        await OpenPagesSection(page);

        Expect.Sequence(Keys(2), await Stored(prefs));
        Expect.Equal("1 new suggested page", Card(page).NewSuggestedText);
    }

    [Fact]
    public async Task Show_all_marks_the_rest_and_clears_the_line()
    {
        var (page, prefs) = await FiveNew();
        await OpenPagesSection(page);

        page.Whole.Pages.ShowAll();
        await page.SeenWritten;

        Expect.Sequence(Keys(25), await Stored(prefs));
        Expect.True(!Card(page).HasNewSuggested, Card(page).NewSuggestedText);
    }

    [Fact]
    public async Task Reopening_the_section_keeps_what_was_seen()
    {
        var (page, prefs) = await FiveNew();
        await OpenPagesSection(page);
        page.Whole.Pages.ShowAll();
        await page.SeenWritten;

        page.CloseConcept();
        await OpenPagesSection(page);

        Expect.Equal((25, false), ((await Stored(prefs)).Count, Card(page).HasNewSuggested));
    }
}
