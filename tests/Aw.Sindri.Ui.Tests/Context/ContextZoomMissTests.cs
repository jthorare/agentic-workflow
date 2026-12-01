using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Context.Whole;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A search that finds none of its items on the whole map is a plain sentence with Clear, not the red banner (#3060).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextZoomMissTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Anchor => (string)GoldenFiles.Node("context-lenses", "map-tabs")["anchor"]!["key"]!;

    private static ContextPageViewModel Page(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    // The by-feature overview of a repo past the tile line (200 nodes): a search on it shows its matches as a list.
    private static FakeSindriApi Tiles() => new()
    {
        WholeMapAnswer = q => q switch
        {
            { Locate.Count: > 0 } => RouteAnswer.Api("context-whole", "locate"),
            { Area: not null } => ContextAnswers.WholeMap(q),
            _ => Overview(),
        },
    };

    private static RouteAnswer Overview()
    {
        var golden = GoldenFiles.Node("context-whole", "areas-over-budget");
        golden["counts"]!["nodes"] = 200;
        return new RouteAnswer(HttpStatusCode.OK, golden.ToJsonString());
    }

    [Fact]
    public async Task Zoom_miss_shows_the_sentence_with_Clear_not_the_banner()
    {
        var page = Page(new FakeSindriApi { WholeMapAnswer = _ => RouteAnswer.Api("context-whole", "draft") });
        await page.Opened(Token);
        page.Whole.Show(WholeMapLayoutTests.Draft("nodes-small") with { Nodes = [], Edges = [] });
        page.AnchorText = Anchor;

        await page.Submit(Token);

        Assert.Equal((Labels.ContextWholeNoMatch, true, false), (page.Problem, page.IsMiss, page.ShowBanner));
        page.ClearSearch();
        Assert.Equal((string.Empty, false), (page.Problem, page.HasProblem));
    }

    [Fact]
    public async Task List_search_with_no_hits_shows_the_sentence_with_Clear_not_the_banner()
    {
        var page = Page(Tiles());
        await page.Opened(Token);
        Assert.True(page.Whole.ShowAreaTiles);
        page.MapSearch = new NoHits();
        page.AnchorText = Anchor;

        await page.Submit(Token);

        Assert.Equal((Labels.ContextWholeNoMatch, true, false), (page.Problem, page.IsMiss, page.ShowBanner));
        page.ClearSearch();
        Assert.Equal((string.Empty, false), (page.Problem, page.HasProblem));
    }

    private sealed class NoHits : IMapSearch
    {
        public Task<IReadOnlyList<MapSearchHit>> Search(string query, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<MapSearchHit>>([]);
    }
}
