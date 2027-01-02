using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A question asked inside a concept is forgotten with its read (#3844): going back to the concept cards or switching repo never brings "The map draws nothing for this question" over the cards.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextStageMessageLeaveConceptTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";
    private const string Billing = "concept:billing";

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

    // The page on an open concept with a question asked in it: the concept's map is ready, so the stage says nothing yet.
    private static async Task<ContextPageViewModel> AskedInsideAConcept()
    {
        var api = new FakeSindriApi
        {
            ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Three()),
            QueryAnswer = _ => Answer(),
            LensesAnswer = EmptyMap,
        };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var page = new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        await page.Opened(Token);
        await page.OpenConcept(Billing, Token);
        page.AnchorText = Question;
        await page.Submit(Token);
        _ = Assert.Single(page.AnswerFiles);   // the question resolved and named its file
        Assert.Equal(string.Empty, page.StageMessage);
        return page;
    }

    [Fact]
    public async Task Going_back_to_the_concepts_after_a_question_leaves_no_stage_sentence()
    {
        var page = await AskedInsideAConcept();

        page.CloseConcept();

        Assert.Null(page.OpenedConceptId);
        Assert.Equal(string.Empty, page.StageMessage);
        Assert.False(page.HasStageMessage);
    }

    [Fact]
    public async Task Switching_repo_after_a_question_leaves_no_stage_sentence()
    {
        var page = await AskedInsideAConcept();

        await page.PickRepo("beta", Token);

        Assert.Equal("beta", page.SelectedRepo);
        Assert.Null(page.OpenedConceptId);
        Assert.Equal(string.Empty, page.StageMessage);
        Assert.False(page.HasStageMessage);
    }
}
