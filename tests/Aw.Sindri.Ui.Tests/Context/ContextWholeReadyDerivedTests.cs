using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>Every page value read from the whole map's ready state is raised when the whole map lands after a question (#3844): the view hears the stage change.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextWholeReadyDerivedTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The engine's answer: one anchor and one code file.
    private static RouteAnswer Answer() => new(HttpStatusCode.OK, new JsonObject
    {
        ["anchors"] = new JsonArray("thing:lanes"),
        ["suggestedAnchors"] = new JsonArray(),
        ["sections"] = new JsonArray(
            Section("graph", Item("thing", "thing:lanes", "lanes", why: "anchor")),
            Section("code", Item("code", "code:" + Recycle, Recycle, "implements"))),
    }.ToJsonString());

    private static JsonObject Section(string name, params JsonObject[] items) => new() { ["name"] = name, ["items"] = new JsonArray(items) };

    private static JsonObject Item(string kind, string node, string title, string why) =>
        new() { ["kind"] = kind, ["node"] = node, ["title"] = title, ["text"] = null, ["why"] = new JsonArray(why) };

    // A lens map that holds the anchor but draws no node.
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
    public async Task The_whole_map_landing_after_a_question_raises_the_stage_sentence_and_hides_the_lens_stack()
    {
        var gate = new TaskCompletionSource();
        var server = new FakeSindriApi { QueryAnswer = _ => Answer(), LensesAnswer = EmptyMap, WholeMapGate = gate };
        var page = Page(server);
        var reading = page.Opened(Token);
        page.AnchorText = Question;
        await page.Submit(Token);
        Assert.True(page.MapVisible, "the lens stack is on the stage while the whole map is read");
        Assert.Equal(Labels.ContextStageEmptyWithFiles(1), page.StageMessage);

        var changed = new HashSet<string>(StringComparer.Ordinal);
        page.PropertyChanged += (_, e) => _ = changed.Add(e.PropertyName ?? string.Empty);
        _ = gate.TrySetResult();
        await reading;

        Assert.False(page.MapVisible);
        Assert.Equal(string.Empty, page.StageMessage);
        Assert.Contains(nameof(ContextPageViewModel.MapVisible), changed);
        Assert.Contains(nameof(ContextPageViewModel.StageMessage), changed);
        Assert.Contains(nameof(ContextPageViewModel.HasStageMessage), changed);
    }
}
