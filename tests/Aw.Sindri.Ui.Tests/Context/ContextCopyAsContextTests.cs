using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>Copy as context puts a resolved question, its files with their reasons and the covering tests on the clipboard as plain lines (#2974, slice 6).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextCopyAsContextTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";
    private const string Pane = "src/Meta/Aw.Meta.Infrastructure/Processes/TmuxLanePane.cs";
    private const string RecycleTest = "tests/Aw.Meta.Tests/LaneRecycleCommandTests.cs";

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

    private static RouteAnswer CodeLens() => new(HttpStatusCode.OK, new JsonObject
    {
        ["schemaVersion"] = 1,
        ["mapVersion"] = "v1@abc",
        ["draft"] = false,
        ["files"] = new JsonArray(
            new JsonObject { ["path"] = Recycle, ["testedBy"] = new JsonArray(RecycleTest) },
            new JsonObject { ["path"] = Pane, ["testedBy"] = new JsonArray() }),
        ["tests"] = new JsonArray(new JsonObject { ["path"] = RecycleTest }),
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

    private static ContextPageViewModel Page(FakeSindriApi api, FakeClipboard clipboard)
    {
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    [Fact]
    public async Task Copy_as_context_puts_the_question_the_files_with_their_reasons_and_the_tests_on_the_clipboard()
    {
        var clipboard = new FakeClipboard();
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(), LensesAnswer = EmptyMap, CodeAnswer = CodeLens() };
        var page = Page(server, clipboard);
        page.AnchorText = Question;
        await page.Submit(Token);

        Assert.True(page.CanCopyAsContext);
        await page.CopyAsContext(Token);

        Assert.Equal(
            "Question: How does aw-meta lane-recycle type into a pane?\n"
            + "\n"
            + "Files:\n"
            + "- src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs: implements\n"
            + "  tested by: tests/Aw.Meta.Tests/LaneRecycleCommandTests.cs\n"
            + "- src/Meta/Aw.Meta.Infrastructure/Processes/TmuxLanePane.cs: implements\n"
            + "\n"
            + "Tests:\n"
            + "- tests/Aw.Meta.Tests/LaneRecycleCommandTests.cs\n",
            clipboard.Text);
    }

    [Fact]
    public async Task Copy_as_context_keeps_the_question_asked_when_the_box_is_edited_afterwards()
    {
        var clipboard = new FakeClipboard();
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(), LensesAnswer = EmptyMap, CodeAnswer = CodeLens() };
        var page = Page(server, clipboard);
        page.AnchorText = Question;
        await page.Submit(Token);
        page.AnchorText = "something else";

        await page.CopyAsContext(Token);

        Assert.StartsWith("Question: " + Question + "\n", clipboard.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_no_answer_the_command_cannot_run_and_the_clipboard_stays_empty()
    {
        var clipboard = new FakeClipboard();
        var page = Page(new FakeSindriApi { LensesAnswer = EmptyMap }, clipboard);

        Assert.False(page.CanCopyAsContext);
        await page.CopyAsContext(Token);

        Assert.Null(clipboard.Text);
    }
}
