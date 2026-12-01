using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A question asked while the whole map is still loading zooms into its answer once when the map lands, unless the person moved on (#4599).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextLateWholeZoomTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string Anchor => (string)GoldenFiles.Node("context-lenses", "map-tabs")["anchor"]!["key"]!;

    private static ContextPageViewModel Page(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    // The first lens read is the golden answer; every later one holds no code files, so the two answers draw different nodes.
    private static Func<LensesQuery, RouteAnswer> FirstThenNarrower()
    {
        var reads = 0;
        return query =>
        {
            if (++reads == 1)
            {
                return ContextAnswers.Lenses(query);
            }

            var map = GoldenFiles.Node("context-lenses", "map-tabs");
            map["bands"]!["code"]!["files"] = new JsonArray();
            return new RouteAnswer(HttpStatusCode.OK, map.ToJsonString());
        };
    }

    // The whole map is held at the gate, the first answer is asked and draws as the neighbourhood.
    private static async Task<(ContextPageViewModel Page, TaskCompletionSource Gate, Task Reading, List<WholeRect> Asked)> Waiting(Func<LensesQuery, RouteAnswer>? lenses = null)
    {
        var gate = new TaskCompletionSource();
        var server = new FakeSindriApi { WholeMapGate = gate };
        if (lenses is not null)
        {
            server.LensesAnswer = lenses;
        }

        var page = Page(server);
        var reading = page.Opened(Token);   // the first whole-map read waits at the gate
        var asked = new List<WholeRect>();
        page.Whole.ZoomRequested += (_, e) => asked.Add(e.Value);
        page.AnchorText = Anchor;
        await page.Submit(Token);
        Assert.False(page.IsZoomedIn, "the whole map is not there yet");
        return (page, gate, reading, asked);
    }

    [Fact]
    public async Task A_question_asked_before_the_whole_map_lands_zooms_into_its_answer_once()
    {
        var (page, gate, reading, asked) = await Waiting();

        _ = gate.TrySetResult();
        await reading;

        _ = Assert.Single(asked);
        Assert.Equal((true, true), (page.ShowWhole, page.IsZoomedIn));
        Assert.NotEmpty(page.Whole.HitKeys);
        Assert.All(page.Whole.HitKeys, key => Assert.Contains(page.Map!.Nodes, n => n.Key == key));
    }

    [Fact]
    public async Task A_question_asked_after_the_first_one_is_not_zoomed_to_the_old_answer()
    {
        var (page, gate, reading, asked) = await Waiting(FirstThenNarrower());
        var oldKeys = page.Map!.Nodes.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
        await page.Submit(Token);   // asked again while the map still loads: the answer is the narrower one
        var newKeys = page.Map!.Nodes.Select(n => n.Key).ToHashSet(StringComparer.Ordinal);
        Assert.True(newKeys.IsProperSubsetOf(oldKeys), "the second answer draws fewer nodes than the first");

        _ = gate.TrySetResult();
        await reading;

        _ = Assert.Single(asked);
        Assert.NotEmpty(page.Whole.HitKeys);
        Assert.All(page.Whole.HitKeys, key => Assert.Contains(key, newKeys));
    }

    [Fact]
    public async Task A_search_cleared_before_the_whole_map_lands_does_not_zoom()
    {
        var (page, gate, reading, asked) = await Waiting();
        page.ClearSearch();

        _ = gate.TrySetResult();
        await reading;

        Assert.Empty(asked);
        Assert.False(page.IsZoomedIn);
    }

    [Fact]
    public async Task A_map_the_person_moved_before_the_whole_map_lands_is_not_zoomed()
    {
        var (page, gate, reading, asked) = await Waiting();
        page.NoteMapMoved();

        _ = gate.TrySetResult();
        await reading;

        Assert.Empty(asked);
        Assert.Equal((true, false), (page.ShowWhole, page.IsZoomedIn));
    }
}
