using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>The "map draws nothing" sentence is about the stage now: once the whole map lands on the stage, the sentence clears (#3844).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextStageMessageWholeReadyTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";
    private const string Pane = "src/Meta/Aw.Meta.Infrastructure/Processes/TmuxLanePane.cs";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The engine's answer for the lane-recycle question: one anchor and two code files.
    private static RouteAnswer LaneRecycleAnswer() => new(HttpStatusCode.OK, new JsonObject
    {
        ["anchors"] = new JsonArray("thing:lanes"),
        ["suggestedAnchors"] = new JsonArray(),
        ["sections"] = new JsonArray(
            Section("graph", Item("thing", "thing:lanes", "lanes", why: "anchor")),
            Section("code",
                Item("code", "code:" + Recycle, Recycle, "implements"),
                Item("code", "code:" + Pane, Pane, "implements"))),
    }.ToJsonString());

    private static JsonObject Section(string name, params JsonObject[] items) => new() { ["name"] = name, ["items"] = new JsonArray(items) };

    private static JsonObject Item(string kind, string node, string title, string why) =>
        new() { ["kind"] = kind, ["node"] = node, ["title"] = title, ["text"] = null, ["why"] = new JsonArray(why) };

    // A lens map that holds the anchor but draws no node: the golden answer with every band emptied.
    private static RouteAnswer EmptyMap(LensesQuery _)
    {
        var map = GoldenFiles.Node("context-lenses", "map-tabs");
        var bands = map["bands"]!;
        bands["intent"]!["records"] = new JsonArray();
        bands["intent"]!["decisions"] = new JsonArray();
        bands["product"]!["own"] = new JsonArray();
        bands["product"]!["neighbors"] = new JsonArray();
        bands["product"]!["affects"] = new JsonArray();
        bands["product"]!["edges"] = new JsonArray();
        bands["code"]!["files"] = new JsonArray();
        map["edges"] = new JsonArray();
        return new RouteAnswer(HttpStatusCode.OK, map.ToJsonString());
    }

    private static ContextPageViewModel Page(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    [Fact]
    public async Task The_map_draws_nothing_sentence_clears_when_the_whole_map_lands_after_the_question()
    {
        var gate = new TaskCompletionSource();
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(), LensesAnswer = EmptyMap, WholeMapGate = gate };
        var page = Page(server);
        var reading = page.Opened(Token);   // the first whole-map read waits at the gate
        page.AnchorText = Question;

        await page.Submit(Token);
        Assert.True(page.HasStageMessage, "the lens draws nothing and the whole map isn't there yet");

        _ = gate.TrySetResult();
        await reading;

        Assert.True(page.ShowWhole);
        Assert.False(page.HasStageMessage, page.StageMessage);   // the stage draws the whole map now, so "draws nothing" is false
    }
}
