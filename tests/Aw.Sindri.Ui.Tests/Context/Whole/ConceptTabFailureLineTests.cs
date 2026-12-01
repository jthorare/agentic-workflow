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
/// The failure line after a failed tab read (#4666), beside <see cref="ConceptTabInFlightTests"/>: the Code read failed while the All list is on screen,
/// so the line and its Retry (which asks for Code) show over the All list. Pressing All, the tab on screen, clears them and asks for nothing.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptTabFailureLineTests
{
    private const string Billing = "concept:billing";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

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

    // The Code tab's read fails; every other read answers.
    private static RouteAnswer Answer(WholeMapQuery query) =>
        query.Concept is null ? ContextAnswers.WholeMap(query)
        : string.Equals(query.ConceptTab, "code", StringComparison.Ordinal) ? new RouteAnswer(HttpStatusCode.InternalServerError, "{}")
        : query.ConceptTab is { } tab ? new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(List(tab, query.Page), SindriApiClient.Json))
        : new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(PagesSectionTests.Scheduling(), SindriApiClient.Json));

    [Fact]
    public async Task Pressing_the_tab_on_screen_after_a_failed_Code_read_clears_the_failure_line_and_asks_for_nothing()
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
        var rowsBefore = page.Whole.Items.Count;
        await page.OpenConceptList("code", 1, Token);
        Expect.True(page.Whole.IsListFailed, "setup: the Code read failed, so the line shows");
        var askedBefore = api.WholeMapAsked.Count;

        page.Whole.ChooseTab("all");

        Expect.True(!page.Whole.IsListFailed, "the failure line of the Code read still shows over the All list");
        Expect.Equal(askedBefore, api.WholeMapAsked.Count);
        Expect.Equal("all", page.Whole.ConceptTab);
        Expect.True(rowsBefore > 0, "setup: the All list has rows");
        Expect.Equal(rowsBefore, page.Whole.Items.Count);
    }
}
