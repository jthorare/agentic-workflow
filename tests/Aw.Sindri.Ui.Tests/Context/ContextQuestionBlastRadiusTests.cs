using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A resolved question shows which test files cover the files it names, from one code lens read that never blocks the answer (#2974, slice 4).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextQuestionBlastRadiusTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";
    private const string Pane = "src/Meta/Aw.Meta.Infrastructure/Processes/TmuxLanePane.cs";
    private const string RecycleTest = "tests/Aw.Meta.Tests/LaneRecycleCommandTests.cs";
    private const string OtherTest = "tests/Aw.Meta.Tests/OtherTests.cs";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer LaneRecycleAnswer() => new(HttpStatusCode.OK, new JsonObject
    {
        ["anchors"] = new JsonArray("thing:lanes"),
        ["suggestedAnchors"] = new JsonArray(),
        ["sections"] = new JsonArray(
            Section("code",
                Item("code:" + Recycle, Recycle, "implements"),
                Item("code:" + Pane, Pane, "implements"))),
    }.ToJsonString());

    private static JsonObject Section(string name, params JsonObject[] items) => new() { ["name"] = name, ["items"] = new JsonArray(items) };

    private static JsonObject Item(string node, string title, string why) =>
        new() { ["kind"] = "code", ["node"] = node, ["title"] = title, ["text"] = null, ["why"] = new JsonArray(why) };

    // The code lens' answer: the recycle file is covered by one test, the pane file by none; a second test is in the answer but covers neither.
    private static RouteAnswer CodeLens() => new(HttpStatusCode.OK, new JsonObject
    {
        ["schemaVersion"] = 1,
        ["mapVersion"] = "v1@abc",
        ["draft"] = false,
        ["files"] = new JsonArray(
            new JsonObject { ["path"] = Recycle, ["testedBy"] = new JsonArray(RecycleTest) },
            new JsonObject { ["path"] = Pane, ["testedBy"] = new JsonArray() }),
        ["tests"] = new JsonArray(new JsonObject { ["path"] = OtherTest }, new JsonObject { ["path"] = RecycleTest }),
        ["callers"] = new JsonObject { ["state"] = "ok", ["reason"] = null, ["items"] = new JsonArray() },
        ["callees"] = new JsonObject { ["state"] = "ok", ["reason"] = null, ["items"] = new JsonArray() },
    }.ToJsonString());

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
    public async Task A_file_lists_the_tests_that_cover_it_and_the_page_lists_those_tests()
    {
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(), LensesAnswer = EmptyMap, CodeAnswer = CodeLens() };
        var page = Page(server);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.Equal([RecycleTest], page.AnswerFiles[0].TestedBy);
        Assert.Equal("Tested by LaneRecycleCommandTests.cs", page.AnswerFiles[0].TestedByText);
        Assert.Empty(page.AnswerFiles[1].TestedBy);
        Assert.Equal([RecycleTest], page.AnswerTests);   // the other test covers none of the listed files
        Assert.True(page.HasAnswerTests);
        Assert.Equal(["thing:lanes"], Assert.Single(server.CodeQueries).Anchors);   // one read, for the answer's anchors
    }

    [Fact]
    public async Task A_failed_code_read_leaves_the_files_list_intact()
    {
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(), LensesAnswer = EmptyMap };   // the fake refuses an anchor it does not know
        var page = Page(server);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.Equal([Recycle, Pane], page.AnswerFiles.Select(f => f.Path).ToList());
        Assert.All(page.AnswerFiles, f => Assert.Empty(f.TestedBy));
        Assert.False(page.HasAnswerTests);
        Assert.False(page.HasProblem);
        _ = Assert.Single(server.CodeQueries);
    }

    [Fact]
    public async Task Anchor_shaped_text_reads_no_code_lens_for_the_files_list()
    {
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(), LensesAnswer = EmptyMap, CodeAnswer = CodeLens() };
        var page = Page(server);
        page.AnchorText = "thing:lanes";

        await page.Submit(Token);

        Assert.Empty(server.CodeQueries);
        Assert.False(page.HasAnswerTests);
    }
}
