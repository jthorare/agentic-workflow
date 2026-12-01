using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>A question asked at the concept cards lists the files the answer names, and clearing the search empties the list (#2974, PR 1).</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptSearchFilesTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";
    private const string Pane = "src/Meta/Aw.Meta.Infrastructure/Processes/TmuxLanePane.cs";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One anchor, two code files in a set order, and a record that is not a file.
    private static RouteAnswer LaneRecycleAnswer() => new(HttpStatusCode.OK, new JsonObject
    {
        ["anchors"] = new JsonArray("thing:lanes"),
        ["suggestedAnchors"] = new JsonArray(),
        ["sections"] = new JsonArray(
            Section("code",
                Item("code", "code:" + Recycle, Recycle, "implements feature:agentic-workflow.src.meta.aw_meta_host", "implements"),
                Item("code", "code:" + Pane, Pane, "implements feature:agentic-workflow.src.meta.aw_meta_infrastructure", "implements")),
            Section("records", Item("record", node: null, "Sindri's Agents page", "One steer route.", "mentions"))),
    }.ToJsonString());

    private static JsonObject Section(string name, params JsonObject[] items) => new() { ["name"] = name, ["items"] = new JsonArray(items) };

    private static JsonObject Item(string kind, string? node, string title, string? text, string why) =>
        new() { ["kind"] = kind, ["node"] = node, ["title"] = title, ["text"] = text, ["why"] = new JsonArray(why) };

    [Fact]
    public async Task A_question_at_the_concept_layer_lists_the_files_the_answer_names()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        api.QueryAnswer = _ => LaneRecycleAnswer();
        var page = await ConceptPage.Shown(api);
        Assert.True(page.ShowConcepts);   // the cards are on stage, not the whole map

        page.AnchorText = Question;
        await page.Submit(Token);

        Assert.Equal([Recycle, Pane], page.AnswerFiles.Select(f => f.Path).ToList());   // the record is not a file; the order is the answer's
        Assert.True(page.HasAnswerFiles);
    }

    [Fact]
    public async Task Clearing_the_concept_search_empties_the_files_list()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        api.QueryAnswer = _ => LaneRecycleAnswer();
        var page = await ConceptPage.Shown(api);
        page.AnchorText = Question;
        await page.Submit(Token);
        Assert.True(page.HasAnswerFiles);   // the list the search filled; fails today with the first fact

        page.ClearSearch();

        Assert.Empty(page.AnswerFiles);
        Assert.False(page.HasAnswerFiles);
    }
}
