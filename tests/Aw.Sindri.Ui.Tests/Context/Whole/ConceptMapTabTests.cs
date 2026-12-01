using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// An opened concept's Map tab (#4830): the sixth tab, after Pages. It reads the concept with <c>tab=map</c>, keeps the member list as the answer on the stage (so the tab strip stays),
/// drops answers that land after the tab or the concept was left, and reads again under a newer map version. The answers are held with the fake's <see cref="FakeSindriApi.WholeMapGate"/>.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptMapTabTests
{
    private const string Billing = "concept:billing";
    private const string Payroll = "concept:payroll";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The version the map answers carry; a test moves it to tell one read from another.
    private sealed class Served
    {
        internal string Version { get; set; } = "v1";

        internal int ListItems { get; set; } = 10;

        internal bool MapHasCut { get; set; } = true;
    }

    // The concept's member list as the server answers it: code rows only.
    private static WholeMapView List(string tab, int page, Served served)
    {
        var map = PagesSectionTests.Scheduling();
        return map with
        {
            MapVersion = served.Version,
            Nodes = [.. (map.Nodes ?? []).Where(static n => n.Kind == "code")],
            Edges = [],
            ConceptList = new WholeConceptList(tab, page, 3, served.ListItems, served.ListItems == 0 ? 0 : 6, served.ListItems == 0 ? 0 : 3, served.ListItems == 0 ? 0 : 1),
        };
    }

    // The concept's cut map: 40 code files of 2,147 nodes, no edge among them.
    private static WholeMapView CutMap(Served served)
    {
        var nodes = Enumerable.Range(0, 40)
            .Select(i => new WholeNode($"code:src/F{i.ToString(CultureInfo.InvariantCulture)}.cs", $"F{i.ToString(CultureInfo.InvariantCulture)}.cs", "code", "area", [], "trusted", "deterministic", 1, Confirmed: false))
            .ToList();
        return PagesSectionTests.Scheduling() with
        {
            MapVersion = served.Version,
            Nodes = nodes,
            Edges = [],
            ConceptMap = served.MapHasCut ? new WholeConceptMap(40, 2147, 612) : null,
        };
    }

    private static RouteAnswer Json(WholeMapView view) => new(HttpStatusCode.OK, JsonSerializer.Serialize(view, SindriApiClient.Json));

    // The map tab asks for the cut map, a list tab for its list, the concept without a tab is its own map (pages and their actions).
    private static RouteAnswer Answer(WholeMapQuery query, Served served) =>
        query.Concept is null ? ContextAnswers.WholeMap(query)
        : string.Equals(query.ConceptTab, "map", StringComparison.Ordinal) ? Json(CutMap(served))
        : query.ConceptTab is { } tab ? Json(List(tab, query.Page, served))
        : Json(PagesSectionTests.Scheduling() with { MapVersion = served.Version });

    private static RouteAnswer StatusAt(int number) =>
        new(HttpStatusCode.OK, GoldenFiles.Api("context-map", "map-tabs-anchor").Replace("\"number\": 1", $"\"number\": {number.ToString(CultureInfo.InvariantCulture)}", StringComparison.Ordinal));

    // The owner opens Billing on map v1: its member list, the All tab, is on the stage. The page is wired to the event stream's follow calls, so a test can send an event.
    private static async Task<(ContextPageViewModel Page, FakeSindriApi Api, Served Served, Func<Task> Event)> Opened()
    {
        var served = new Served();
        var api = new FakeSindriApi
        {
            WholeMapAnswer = query => Answer(query, served),
            ContextConceptsAnswer = static _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing"), AConcepts.Concept(Payroll, "Payroll")])),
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
        return (page, api, served, Event);

        async Task Event()
        {
            foreach (var follow in follows)
            {
                await follow(url, Token);
            }
        }
    }

    private static IEnumerable<string> Selected(ContextPageViewModel page) => page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key);

    private static int MapReads(FakeSindriApi api) => api.WholeMapAsked.Count(static q => string.Equals(q.ConceptTab, "map", StringComparison.Ordinal));

    // The Map tab pressed and its cut map drawn.
    private static async Task MapChosen(ContextPageViewModel page)
    {
        page.Whole.ChooseTab("map");
        await page.ConceptMapRead;
        await page.Whole.ConceptMapLaidOut;
    }

    [Fact]
    public async Task Choosing_Map_reads_tab_map_and_keeps_the_list_answer()
    {
        var (page, api, _, _) = await Opened();

        await MapChosen(page);

        var asked = api.WholeMapAsked[^1];
        Expect.Equal(("map", Billing), (asked.ConceptTab, asked.Concept));
        Expect.True(page.Whole.IsMapTab, "the Map tab was pressed, yet it is not the chosen one");
        Expect.True(page.Whole.IsConceptList, "the member list is no longer the answer on the stage");
        Expect.Equal("all", page.Whole.ConceptTab);
        Expect.Equal(ConceptMapState.Ready, page.Whole.ConceptMapState);
        Expect.True(page.Whole.ConceptMapGeometry is { Nodes.Count: 40 }, "the cut map's 40 nodes are not laid out");
        Expect.Sequence(["map"], Selected(page));
    }

    [Fact]
    public async Task The_tab_strip_stays_while_the_map_is_chosen()
    {
        var (page, _, _, _) = await Opened();

        await MapChosen(page);

        Expect.Sequence(["all", "code", "feature", "record", "pages", "map"], page.Whole.ConceptTabs.Select(static t => t.Key));
        Expect.Equal("Map", page.Whole.ConceptTabs[^1].Text);
        Expect.True(page.Whole.ShowConceptMap && !page.Whole.ShowListBody, "the map shows over the list's body");
    }

    [Fact]
    public async Task Choosing_a_list_tab_after_Map_shows_the_list_without_a_read_for_Map()
    {
        var (page, api, _, _) = await Opened();
        await MapChosen(page);
        var asked = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");

        Expect.Equal(asked, api.WholeMapAsked.Count);   // the All list is the one on screen: nothing to ask for
        Expect.Equal(1, MapReads(api));
        Expect.True(page.Whole.ShowListBody && !page.Whole.ShowConceptMap, "the list's body does not show again");
        Expect.Equal(ConceptMapState.None, page.Whole.ConceptMapState);
        Expect.Sequence(["all"], Selected(page));
    }

    [Fact]
    public async Task A_failed_map_read_shows_the_failure_and_Try_again_reads_again()
    {
        var (page, api, served, _) = await Opened();
        api.WholeMapAnswer = static query => string.Equals(query.ConceptTab, "map", StringComparison.Ordinal) ? new RouteAnswer(HttpStatusCode.InternalServerError, "{}") : new RouteAnswer(HttpStatusCode.OK, "{}");
        page.Whole.ChooseTab("map");
        await page.ConceptMapRead;
        Expect.Equal((ConceptMapState.Failed, Labels.ContextWholeConceptMapFailed), (page.Whole.ConceptMapState, page.Whole.ConceptMapText));
        Expect.True(page.Whole.IsConceptList, "the failed map took the member list from the stage");

        api.WholeMapAnswer = query => Answer(query, served);
        page.Whole.RetryConceptMap();
        await page.ConceptMapRead;
        await page.Whole.ConceptMapLaidOut;

        Expect.Equal(2, MapReads(api));
        Expect.Equal(ConceptMapState.Ready, page.Whole.ConceptMapState);
    }

    [Fact]
    public async Task A_late_map_answer_for_another_concept_is_dropped()
    {
        var (page, api, _, _) = await Opened();
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        page.Whole.ChooseTab("map");
        var read = page.ConceptMapRead;
        api.WholeMapGate = null;

        page.CloseConcept();
        await page.OpenConcept(Payroll, Token);
        hold.SetResult();
        await read;

        Expect.Equal(Payroll, page.OpenedConceptId);
        Expect.Equal((false, ConceptMapState.None, string.Empty), (page.Whole.IsMapTab, page.Whole.ConceptMapState, page.Whole.ConceptMapVersion));
        Expect.True(page.Whole.ConceptMapGeometry is null, "the other concept's map was drawn");
        Expect.Sequence(["all"], Selected(page));
    }

    [Fact]
    public async Task An_older_map_read_never_replaces_a_newer_one()
    {
        var (page, api, served, _) = await Opened();
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        page.Whole.ChooseTab("map");
        var older = page.ConceptMapRead;
        api.WholeMapGate = null;
        served.Version = "v2";
        await page.ReadConceptMap(Token);   // the newer read answers first, from map v2
        await page.Whole.ConceptMapLaidOut;

        served.Version = "v1";
        hold.SetResult();   // the older read answers last; the fake builds its answer when it is released
        await older;
        await page.Whole.ConceptMapLaidOut;

        Expect.Equal("v2", page.Whole.ConceptMapVersion);
    }

    [Fact]
    public async Task An_empty_concept_cannot_choose_Map()
    {
        var (page, api, served, _) = await Opened();
        served.ListItems = 0;
        await page.OpenConceptList("all", 1, Token);
        var asked = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("map");

        Expect.True(!page.Whole.ConceptTabs[^1].CanChoose, "an empty concept can choose its Map tab");
        Expect.Equal(asked, api.WholeMapAsked.Count);
        Expect.Equal((false, ConceptMapState.None), (page.Whole.IsMapTab, page.Whole.ConceptMapState));
    }

    [Fact]
    public async Task The_cut_line_says_40_of_2147()
    {
        var (page, _, _, _) = await Opened();

        await MapChosen(page);

        Assert.Contains("40 of 2,147", page.Whole.ConceptMapText, StringComparison.Ordinal);
        Assert.Equal(Labels.ContextWholeConceptMapNoLinks(40), page.Whole.ConceptMapNote);   // 40 nodes and no link among them says so
    }

    [Fact]
    public async Task An_answer_without_ConceptMap_is_a_failure()
    {
        var (page, _, served, _) = await Opened();
        served.MapHasCut = false;   // a server that answers tab=map as the All list

        page.Whole.ChooseTab("map");
        await page.ConceptMapRead;

        Expect.Equal(ConceptMapState.Failed, page.Whole.ConceptMapState);
        Expect.True(page.Whole.ConceptMapGeometry is null, "a blank canvas was drawn for an answer without a cut");
    }

    [Fact]
    public async Task A_newer_map_version_reads_the_map_again_under_the_Map_tab()
    {
        var (page, api, served, sendEvent) = await Opened();
        await MapChosen(page);
        Expect.Equal("v1", page.Whole.ConceptMapVersion);

        served.Version = "v2";
        api.MapStatusAnswer = StatusAt(2);
        await sendEvent();
        await page.ConceptMapRead;
        await page.Whole.ConceptMapLaidOut;

        Expect.Equal(2, MapReads(api));
        Expect.Equal("v2", page.Whole.ConceptMapVersion);
        Expect.Equal((true, ConceptMapState.Ready), (page.Whole.IsMapTab, page.Whole.ConceptMapState));
        Expect.Sequence(["map"], Selected(page));
    }
}
