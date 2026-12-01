using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A partial name the exact read refuses with choices lists its ranked matches when the whole map is ready (#4434); an exact name never searches.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextPartialNameSearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Anchor => (string)GoldenFiles.Node("context-lenses", "map-tabs")["anchor"]!["key"]!;

    private static ContextPageViewModel Page(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    // The exact read's refusal for "Invoice": SND-CONTEXT-003 with five choices.
    private static RouteAnswer WithChoices()
    {
        string[] numbers = ["001", "002", "003", "004", "005"];
        var anchors = string.Join(',', numbers.Select(n => "\"concept:invoice.invoice-" + n + "\""));
        var choices = string.Join(',', numbers.Select(n => "{\"key\":\"concept:invoice.invoice-" + n + "\",\"label\":\"Invoice " + n + "\",\"kind\":\"concept\"}"));
        var body = "{\"type\":\"about:blank\",\"title\":\"SND-CONTEXT-003\",\"status\":404,\"detail\":\"no node is named 'Invoice'\",\"traceId\":\"<trace>\",\"suggestedAnchors\":[" + anchors + "],\"choices\":[" + choices + "]}";
        return new RouteAnswer(HttpStatusCode.NotFound, body);
    }

    // The ranked search's answer: one hit per (key, label).
    private static RouteAnswer Hits(params (string Key, string Label)[] hits)
    {
        var rows = string.Join(',', hits.Select(h => "{\"key\":\"" + h.Key + "\",\"kind\":\"code\",\"label\":\"" + h.Label + "\",\"repo\":null,\"area\":\"feature:billing\",\"score\":3.1,\"matched\":\"title\",\"snippet\":\"" + h.Label + "\",\"trust\":\"trusted\"}"));
        return new RouteAnswer(HttpStatusCode.OK, "{\"mapVersion\":\"v1\",\"total\":" + hits.Length + ",\"hits\":[" + rows + "]}");
    }

    // The by-feature overview of a repo past the tile line (200 nodes): the matches are the ranked list.
    private static FakeSindriApi Tiles()
    {
        return new FakeSindriApi
        {
            LensesAnswer = _ => WithChoices(),
            ContextSearchAnswer = _ => Hits(("code:src/Invoice001.cs", "Invoice 001"), ("code:src/Invoice002.cs", "Invoice 002"), ("code:src/Invoice003.cs", "Invoice 003")),
            WholeMapAnswer = q => q switch
            {
                { Area: not null } => ContextAnswers.WholeMap(q),
                { Locate.Count: > 0 } => RouteAnswer.Api("context-whole", "locate"),
                _ => Overview(),
            },
        };
    }

    private static RouteAnswer Overview()
    {
        var golden = GoldenFiles.Node("context-whole", "areas-over-budget");
        golden["counts"]!["nodes"] = 200;
        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }

    [Fact]
    public async Task A_partial_name_on_a_ready_tile_map_lists_its_ranked_matches()
    {
        var api = Tiles();
        var page = Page(api);
        await page.Opened(Token);
        Assert.True(page.Whole.ShowAreaTiles);
        page.AnchorText = "Invoice";

        await page.Submit(Token);

        Assert.Equal(["Invoice 001", "Invoice 002", "Invoice 003"], page.Whole.Items.Select(i => i.Label), StringComparer.Ordinal);
        Assert.True(page.Whole.IsSearchList);
        Assert.False(page.HasChoices);
        Assert.Equal("Invoice", Assert.Single(api.ContextSearchAsked).Q);
    }

    [Fact]
    public async Task A_partial_name_on_a_ready_canvas_map_zooms_to_its_matches()
    {
        var api = new FakeSindriApi { LensesAnswer = _ => WithChoices() };
        var page = Page(api);
        await page.Opened(Token);
        Assert.False(page.Whole.ShowAreaTiles);
        var nodes = page.Whole.Geometry!.Nodes;
        api.ContextSearchAnswer = _ => Hits((nodes[0].Key, "First"), (nodes[1].Key, "Second"));
        page.AnchorText = "Invoice";

        await page.Submit(Token);

        Assert.True(page.IsZoomedIn);
        Assert.Contains(nodes[0].Key, page.Whole.HitKeys);
        Assert.Contains(nodes[1].Key, page.Whole.HitKeys);
        Assert.False(page.HasChoices);
        Assert.Equal("Invoice", Assert.Single(api.ContextSearchAsked).Q);
    }

    [Fact]
    public async Task A_partial_name_before_the_whole_map_is_ready_shows_did_you_mean_and_never_searches()
    {
        var api = new FakeSindriApi { LensesAnswer = _ => WithChoices() };
        var page = Page(api);
        Assert.False(page.Whole.IsReady);
        page.AnchorText = "Invoice";

        await page.Submit(Token);

        Assert.True(page.HasChoices);
        Assert.Contains("No item is named 'Invoice'", page.Problem, StringComparison.Ordinal);
        Assert.Empty(api.ContextSearchAsked);
    }

    [Fact]
    public async Task A_partial_name_the_search_finds_nothing_for_keeps_did_you_mean()
    {
        var api = Tiles();
        api.ContextSearchAnswer = _ => Hits();
        var page = Page(api);
        await page.Opened(Token);
        page.AnchorText = "Invoice";

        await page.Submit(Token);

        Assert.True(page.HasChoices);
        Assert.Contains("No item is named 'Invoice'", page.Problem, StringComparison.Ordinal);
        Assert.Single(api.ContextSearchAsked);
    }

    [Fact]
    public async Task An_exact_name_reads_the_lens_and_never_calls_the_search()
    {
        var api = new FakeSindriApi();
        var page = Page(api);
        await page.Opened(Token);
        page.AnchorText = Anchor;

        await page.Submit(Token);

        Assert.True(page.HasStack);
        Assert.Empty(api.ContextSearchAsked);
    }
}
