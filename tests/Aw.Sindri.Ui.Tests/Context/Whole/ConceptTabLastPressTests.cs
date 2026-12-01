using System.Globalization;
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
/// The last list tab pressed on an opened concept is the tab shown (#4641): a tab pressed while another tab's list is still read is asked for, also when it is the tab of the
/// list on screen, so the older list's answer is dropped when it lands. A page turn of the tab on screen is left alone, and a newer map read under the Pages tab keeps the tab.
/// The answers are held with the fake's <see cref="FakeSindriApi.WholeMapGate"/>: a read that began while a gate was set waits for that gate.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptTabLastPressTests
{
    private const string Billing = "concept:billing";
    private const string Week = "surface:screen/week";

    private static readonly string[] _pageNames = ["Time-off request", "Schedule week", "Availability"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The concept's member list as the server answers it: code rows and the keys of the concept's pages; the page nodes and their actions are not in a list answer.
    private static WholeMapView List(string tab, int page, string version)
    {
        var map = PagesSectionTests.Scheduling();
        return map with
        {
            MapVersion = version,
            Nodes = [.. (map.Nodes ?? []).Where(static n => n.Kind == "code")],
            Edges = [],
            ConceptList = new WholeConceptList(tab, page, 3, 10, 6, 3, 1),
        };
    }

    private static RouteAnswer Json(WholeMapView view) => new(HttpStatusCode.OK, JsonSerializer.Serialize(view, SindriApiClient.Json));

    // A tab asks for the list; the concept asked without a tab is its own map, which holds the pages and their actions.
    private static RouteAnswer Answer(WholeMapQuery query, string version) =>
        query.Concept is null ? ContextAnswers.WholeMap(query)
        : (query.ConceptTab is null || string.Equals(query.ConceptTab, "pages", StringComparison.Ordinal)) ? Json(PagesSectionTests.Scheduling() with { MapVersion = version })
        : Json(List(query.ConceptTab!, query.Page, version));

    private static RouteAnswer StatusAt(int number) =>
        new(HttpStatusCode.OK, GoldenFiles.Api("context-map", "map-tabs-anchor").Replace("\"number\": 1", $"\"number\": {number.ToString(CultureInfo.InvariantCulture)}", StringComparison.Ordinal));

    // The owner opens Billing on map v1: its member list, the All tab, is on the stage. The page is wired to the event stream's follow calls, so a test can send an event.
    private static async Task<(ContextPageViewModel Page, FakeSindriApi Api, Func<Task> Event)> Opened()
    {
        var api = new FakeSindriApi
        {
            WholeMapAnswer = static query => Answer(query, "v1"),
            ContextConceptsAnswer = static _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing") with { SuggestedPages = [Week] }])),
        };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var catalog = new CatalogViewModel(clipboard, clock);
        var url = new Uri("http://127.0.0.1:1/");
        catalog.Show(url, api, (await api.Commands(url, Token)).Value);
        var follows = new List<Func<Uri, CancellationToken, Task>>();
        var page = new ContextPageViewModel(new ContextPorts(api, () => url, clipboard, clock, catalog, follows.Add, Prefs: new Preferences(new InMemoryPreferencesStore())));
        await page.Opened(Token);

        await page.OpenConcept(Billing, Token);
        Expect.True(page.Whole.IsConceptList, "the opened concept shows its member list");
        Expect.Sequence(["all"], Selected(page));
        return (page, api, Event);

        async Task Event()
        {
            foreach (var follow in follows)
            {
                await follow(url, Token);
            }
        }
    }

    // The read a press or a page turn starts (ChooseTab raises ConceptListRequested and the page runs this read), held open; called here so the test can await its answer.
    private static (Task Read, TaskCompletionSource Hold) AskedAndHeld(ContextPageViewModel page, FakeSindriApi api, string tab, int listPage)
    {
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        var read = page.OpenConceptList(tab, listPage, Token);
        api.WholeMapGate = null;
        return (read, hold);
    }

    private static IEnumerable<string> Selected(ContextPageViewModel page) => page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key);

    // Whether the press asked the server for the All list, first page, as the newest read.
    private static bool PressAskedForAll(FakeSindriApi api, int askedBefore)
    {
        var asked = api.WholeMapAsked;
        return asked.Count > askedBefore && asked[^1].Page == 1
            && string.Equals(asked[^1].ConceptTab, "all", StringComparison.Ordinal) && string.Equals(asked[^1].Concept, Billing, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_All_tab_pressed_while_the_Code_list_is_read_stays_shown_when_the_Code_answer_lands()
    {
        var (page, api, _) = await Opened();
        var (code, hold) = AskedAndHeld(page, api, "code", 1);
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");

        var pressAsked = PressAskedForAll(api, askedBefore);
        if (pressAsked)
        {
            await page.OpenConceptList("all", 1, Token);   // the press's own read is not handed to the test: the same read asked again is awaited
        }

        hold.SetResult();   // released before any assertion, so no read stays held when one fails
        await code;

        Expect.True(pressAsked, "the All press asked for nothing while the Code list was read");
        Expect.Sequence(["all"], Selected(page));
        Expect.Equal("all", page.Whole.ConceptTab);
        Expect.True(!page.Whole.ListLoading, "every read has landed, yet the list still reads as loading");
    }

    [Fact]
    public async Task The_All_tab_pressed_last_over_a_Code_and_a_Feature_press_stays_shown_when_both_answers_land()
    {
        var (page, api, _) = await Opened();
        var (code, codeHold) = AskedAndHeld(page, api, "code", 1);
        var featureHold = new TaskCompletionSource();
        api.WholeMapGate = featureHold;
        page.Whole.ChooseTab("feature");
        api.WholeMapGate = null;
        var featureAsked = api.WholeMapAsked[^1].ConceptTab;
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");

        var pressAsked = PressAskedForAll(api, askedBefore);
        if (pressAsked)
        {
            await page.OpenConceptList("all", 1, Token);
        }

        featureHold.SetResult();
        codeHold.SetResult();
        await code;

        Expect.Equal("feature", featureAsked);   // the Features press was a read of its own, held like the Code one
        Expect.True(pressAsked, "the All press asked for nothing while the Code and Features lists were read");
        Expect.Sequence(["all"], Selected(page));
        Expect.Equal("all", page.Whole.ConceptTab);
        Expect.True(!page.Whole.ListLoading, "every read has landed, yet the list still reads as loading");
    }

    [Fact]
    public async Task The_tab_on_screen_pressed_while_its_own_page_turn_is_read_asks_for_nothing_and_the_page_shows()
    {
        var (page, api, _) = await Opened();
        var (turn, hold) = AskedAndHeld(page, api, "all", 2);
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");

        var askedAfter = api.WholeMapAsked.Count;
        hold.SetResult();
        await turn;

        Expect.Equal(askedBefore, askedAfter);
        Expect.Equal(("all", 2), (page.Whole.ConceptTab, page.Whole.ConceptPage));
        Expect.Sequence(["all"], Selected(page));
        Expect.True(!page.Whole.ListLoading, "page 2 landed, yet the list still reads as loading");
    }

    [Fact]
    public async Task A_newer_map_read_while_the_Pages_tab_is_chosen_keeps_the_tab_and_its_pages()
    {
        var (page, api, sendEvent) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        Expect.Sequence(_pageNames, page.Whole.Pages.Rows.Select(static r => r.Name));
        var askedBefore = api.WholeMapAsked.Count;

        api.WholeMapAnswer = static query => Answer(query, "v2");
        api.MapStatusAnswer = StatusAt(2);
        await sendEvent();
        await page.ConceptPagesRead;

        Expect.True(api.WholeMapAsked.Count > askedBefore, "the event of map v2 read nothing again");
        Expect.Equal(Labels.ContextWholeHead("v2"), page.Whole.Head);
        Expect.Equal((true, true, false), (page.Whole.IsPagesTab, page.Whole.ShowPages, page.Whole.Pages.IsLoading));
        Expect.Sequence(["pages"], Selected(page));
        Expect.Sequence(_pageNames, page.Whole.Pages.Rows.Select(static r => r.Name));
    }
}
