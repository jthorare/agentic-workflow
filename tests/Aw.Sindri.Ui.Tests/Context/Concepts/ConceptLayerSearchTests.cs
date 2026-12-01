using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>Typing in the concept search filters the loaded concepts by name at once; the server read for summary and member text follows after a pause and only appends (#2976).</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptLayerSearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ContextConceptsView Big()
    {
        List<ContextConcept> concepts = [.. Enumerable.Range(0, 500).Select(i => AConcepts.Concept("concept:area-" + i, $"Area {i:000}", code: i + 1))];
        concepts.Add(AConcepts.Concept("concept:billing", "Billing", code: 5));
        concepts.Add(AConcepts.Concept("concept:late-billing", "Late billing", code: 50));
        concepts.Add(AConcepts.Concept("concept:invoices", "Invoices", summary: "Runs the billing cycle.", code: 9));
        return AConcepts.Ok(concepts);
    }

    private static FakeSindriApi Serving()
    {
        var located = JsonNode.Parse(GoldenFiles.Api("context-whole", "locate"))!;   // why: the golden is a JSON object
        foreach (var entry in located["located"]!.AsArray())   // why: the golden lists what it located
        {
            entry!["concept"] = new JsonArray("concept:invoices", "concept:billing");   // why: every located entry is an object; billing is a name match too
        }

        var api = ConceptPage.Serving(Big());
        api.WholeMapAnswer = query => query.Locate.Count > 0 ? new RouteAnswer(System.Net.HttpStatusCode.OK, located.ToJsonString()) : ContextAnswers.WholeMap(query);
        return api;
    }

    private static string[] Names(ContextPageViewModel page) => [.. page.Concepts.Rows.OfType<ConceptTileViewModel>().Select(t => t.Name)];

    [Fact]
    public async Task Typing_a_name_shows_its_matches_ranked_without_any_server_read()
    {
        var api = Serving();
        var page = await ConceptPage.Shown(api, time: new FakeTimeProvider());

        page.AnchorText = "bill";

        Expect.Sequence(["Billing", "Late billing"], Names(page));
        Assert.DoesNotContain(api.ContextLog, l => l.StartsWith("query:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Typing_collapses_the_sections_into_one_matches_list()
    {
        var page = await ConceptPage.Shown(Serving(), time: new FakeTimeProvider());

        page.AnchorText = "bill";

        Expect.Sequence(["Matches"], page.Concepts.Rows.OfType<ConceptHeaderRow>().Select(h => h.Text));
    }

    [Fact]
    public async Task The_server_answer_appends_only_hits_the_names_did_not_show_after_the_pause()
    {
        var clock = new FakeTimeProvider();
        var api = Serving();
        var page = await ConceptPage.Shown(api, time: clock);
        page.AnchorText = "bill";

        clock.Advance(ContextPageViewModel.SearchDebounce);
        await page.SearchSettled;

        Expect.Sequence(["Billing", "Late billing", "Invoices"], Names(page));
        Assert.Contains("query:bill", api.ContextLog);
    }

    [Fact]
    public async Task The_server_read_waits_for_the_pause()
    {
        var clock = new FakeTimeProvider();
        var api = Serving();
        var page = await ConceptPage.Shown(api, time: clock);

        page.AnchorText = "bill";
        clock.Advance(ContextPageViewModel.SearchDebounce - TimeSpan.FromMilliseconds(1));

        Assert.DoesNotContain("query:bill", api.ContextLog);
    }

    [Fact]
    public async Task Clearing_the_box_restores_the_sections()
    {
        var page = await ConceptPage.Shown(Serving(), time: new FakeTimeProvider());
        page.AnchorText = "bill";

        page.ClearSearch();

        Assert.Contains(page.Concepts.Rows.OfType<ConceptHeaderRow>(), h => string.Equals(h.Key, "all", StringComparison.Ordinal));
        Assert.Equal(503, page.Concepts.Rows.OfType<ConceptTileViewModel>().Count());
    }
}
