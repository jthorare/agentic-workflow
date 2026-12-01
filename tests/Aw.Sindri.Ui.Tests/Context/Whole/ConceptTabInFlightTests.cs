using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// The list tab asked for last on an opened concept (#4641), beside <see cref="ConceptTabLastPressTests"/>: a tab pressed again while its own list is read asks once,
/// a list read that failed leaves no tab "being read" behind, and the tab being read pressed over the Pages tab only hides the section.
/// The answers are held with the fake's <see cref="FakeSindriApi.WholeMapGate"/>: a read that began while a gate was set waits for that gate.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptTabInFlightTests
{
    private const string Billing = "concept:billing";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The concept's member list as the server answers it: code rows only.
    private static WholeMapView List(string tab, int page)
    {
        var map = PagesSectionTests.Scheduling();
        return map with
        {
            Nodes = [.. (map.Nodes ?? []).Where(static n => n.Kind == "code")],
            Edges = [],
            ConceptList = new WholeConceptList(tab, page, 3, 10, 6, 3, 1),
        };
    }

    // A tab asks for the list; the concept asked without a tab is its own map, which holds the pages and their actions.
    private static RouteAnswer Answer(WholeMapQuery query) =>
        query.Concept is null ? ContextAnswers.WholeMap(query)
        : (query.ConceptTab is null || string.Equals(query.ConceptTab, "pages", StringComparison.Ordinal)) ? new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(PagesSectionTests.Scheduling(), SindriApiClient.Json))
        : new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(List(query.ConceptTab!, query.Page), SindriApiClient.Json));

    // The owner opens Billing: its member list, the All tab, is on the stage.
    private static async Task<(ContextPageViewModel Page, FakeSindriApi Api)> Opened()
    {
        var api = new FakeSindriApi
        {
            WholeMapAnswer = Answer,
            ContextConceptsAnswer = static _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing")])),
        };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var catalog = new CatalogViewModel(clipboard, clock);
        var url = new Uri("http://127.0.0.1:1/");
        catalog.Show(url, api, (await api.Commands(url, Token)).Value);
        var page = new ContextPageViewModel(new ContextPorts(api, () => url, clipboard, clock, catalog, static _ => { }, Prefs: new Preferences(new InMemoryPreferencesStore())));
        await page.Opened(Token);

        await page.OpenConcept(Billing, Token);
        Expect.True(page.Whole.IsConceptList, "the opened concept shows its member list");
        Expect.Sequence(["all"], Selected(page));
        return (page, api);
    }

    // The read a tab's press starts (ChooseTab raises ConceptListRequested and the page runs this read), held open; called here so the test can await its answer.
    private static (Task Read, TaskCompletionSource Hold) AskedAndHeld(ContextPageViewModel page, FakeSindriApi api, string tab)
    {
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        var read = page.OpenConceptList(tab, 1, Token);
        api.WholeMapGate = null;
        return (read, hold);
    }

    private static IEnumerable<string> Selected(ContextPageViewModel page) => page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key);

    [Fact]
    public async Task The_Code_tab_pressed_again_while_its_list_is_read_asks_for_nothing_more()
    {
        var (page, api) = await Opened();
        var (code, hold) = AskedAndHeld(page, api, "code");
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("code");

        var askedAfter = api.WholeMapAsked.Count;
        hold.SetResult();   // released before any assertion, so no read stays held when one fails
        await code;

        Expect.Equal(askedBefore, askedAfter);
        Expect.Sequence(["code"], Selected(page));
        Expect.Equal("code", page.Whole.ConceptTab);
        Expect.True(!page.Whole.ListLoading, "the Code list landed, yet the list still reads as loading");
    }

    [Fact]
    public async Task A_Code_read_that_failed_is_no_longer_the_tab_asked_for_last()
    {
        var (page, api) = await Opened();
        api.WholeMapAnswer = static query => string.Equals(query.ConceptTab, "code", StringComparison.Ordinal) ? new RouteAnswer(HttpStatusCode.InternalServerError, "{}") : Answer(query);
        await page.OpenConceptList("code", 1, Token);
        Expect.Equal((false, true), (page.Whole.ListLoading, page.Whole.IsListFailed));
        Expect.Sequence(["all"], Selected(page));   // the All list is still the one on screen
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");
        var askedByAll = api.WholeMapAsked.Count;
        api.WholeMapAnswer = Answer;
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        page.Whole.ChooseTab("code");
        api.WholeMapGate = null;
        var askedByCode = api.WholeMapAsked;
        await page.OpenConceptList("code", 1, Token);   // the press's own read is not handed to the test: the same read asked again is awaited, the held one is dropped as the older
        hold.SetResult();

        Expect.Equal(askedBefore, askedByAll);   // All is on screen and no list is read: nothing to ask for
        Expect.Equal(askedBefore + 1, askedByCode.Count);   // no Code read is in flight after the failure: the press asks for it
        Expect.Equal(("code", 1), (askedByCode[^1].ConceptTab, askedByCode[^1].Page));
        Expect.Sequence(["code"], Selected(page));
        Expect.Equal((false, false), (page.Whole.ListLoading, page.Whole.IsListFailed));
    }

    [Fact]
    public async Task The_tab_being_read_pressed_over_the_Pages_tab_hides_the_section_and_asks_for_nothing_more()
    {
        var (page, api) = await Opened();
        var (code, hold) = AskedAndHeld(page, api, "code");
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        Expect.True(page.Whole.IsPagesTab, "the Pages tab was pressed, yet it is not the chosen one");
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("code");

        var askedAfter = api.WholeMapAsked.Count;
        var hiddenAtPress = !page.Whole.IsPagesTab && !page.Whole.ShowPages;
        hold.SetResult();
        await code;

        Expect.Equal(askedBefore, askedAfter);
        Expect.True(hiddenAtPress, "the section still showed after the Code tab was pressed");
        Expect.True(!page.Whole.ShowPages, "the section shows again after the Code list answered");
        Expect.Sequence(["code"], Selected(page));
        Expect.Equal("code", page.Whole.ConceptTab);
    }
}
