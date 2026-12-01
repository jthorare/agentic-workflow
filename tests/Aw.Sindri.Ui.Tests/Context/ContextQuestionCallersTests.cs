using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>A resolved question shows which files outside the answer call into each file it names, from one file-callers read that never blocks the answer (#4836).</summary>
[Lane(TestLane.Unit)]
public sealed class ContextQuestionCallersTests
{
    private const string Question = "How does aw-meta lane-recycle type into a pane?";
    private const string Recycle = "src/Meta/Aw.Meta.Host/Commands/LaneRecycleCommand.cs";
    private const string Pane = "src/Meta/Aw.Meta.Infrastructure/Processes/TmuxLanePane.cs";
    private const string Repo = "aw-meta";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static RouteAnswer LaneRecycleAnswer(params string[] files) => new(HttpStatusCode.OK, new JsonObject
    {
        ["anchors"] = new JsonArray("thing:lanes"),
        ["suggestedAnchors"] = new JsonArray(),
        ["sections"] = new JsonArray(new JsonObject
        {
            ["name"] = "code",
            ["items"] = new JsonArray([.. files.Select(f => (JsonNode)new JsonObject { ["kind"] = "code", ["node"] = "code:" + f, ["title"] = f, ["text"] = null, ["why"] = new JsonArray("implements") })]),
        }),
    }.ToJsonString());

    // The lenses answer with one code file that names its repo, or with none.
    private static Func<LensesQuery, RouteAnswer> Lenses(bool withRepo) => _ =>
    {
        var map = GoldenFiles.Node("context-lenses", "map-tabs");
        var bands = map["bands"]!;
        bands["intent"]!["records"] = new JsonArray();
        bands["intent"]!["decisions"] = new JsonArray();
        bands["product"]!["own"] = new JsonArray();
        bands["product"]!["neighbors"] = new JsonArray();
        bands["product"]!["affects"] = new JsonArray();
        bands["product"]!["edges"] = new JsonArray();
        var files = new JsonArray();
        if (withRepo)
        {
            files.Add(new JsonObject
            {
                ["path"] = Recycle,
                ["implements"] = new JsonArray("thing:lanes"),
                ["tests"] = new JsonArray(),
                ["provenance"] = "model",
                ["confidence"] = 0.7,
                ["confirmed"] = false,
                ["suggested"] = true,
                ["linkId"] = null,
                ["label"] = Recycle,
                ["kind"] = "code",
                ["trust"] = "untrusted",
                ["repo"] = Repo,
            });
        }

        bands["code"]!["files"] = files;
        map["edges"] = new JsonArray();
        return new RouteAnswer(HttpStatusCode.OK, map.ToJsonString());
    };

    private static JsonObject Hit(string file, string name) => new() { ["ref"] = $"{Repo}:{file}#{name}", ["kind"] = "method", ["name"] = name, ["file"] = file, ["startLine"] = 3, ["endLine"] = 9, ["signature"] = name + "()", ["exported"] = true };

    private static JsonObject Row(string calleeFile, string callerFile) => new()
    {
        ["callee"] = Hit(calleeFile, "Run"),
        ["caller"] = Hit(callerFile, "Start"),
        ["line"] = 5,
        ["kind"] = "calls",
        ["basis"] = "syntax",
        ["confidence"] = "certain",
        ["coverage"] = "full",
    };

    private static RouteAnswer Callers(params JsonObject[] rows) => new(HttpStatusCode.OK, new JsonObject
    {
        ["stamp"] = new JsonObject { ["repo"] = Repo, ["commit"] = "0123456789abcdef", ["builtAt"] = "2026-10-20T12:00:00Z", ["state"] = "ok" },
        ["rows"] = new JsonArray([.. rows]),
        ["unresolvedCount"] = 0,
        ["truncated"] = false,
    }.ToJsonString());

    private static ContextPageViewModel Page(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return new ContextPageViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
    }

    [Fact]
    public async Task Each_file_lists_the_outside_files_that_call_it_from_one_read_for_the_top_five_files()
    {
        string[] files = [Recycle, Pane, "src/a/A1.cs", "src/a/A2.cs", "src/a/A3.cs", "src/a/A4.cs"];
        var server = new FakeSindriApi
        {
            QueryAnswer = _ => LaneRecycleAnswer(files),
            LensesAnswer = Lenses(withRepo: true),
            FileCallersAnswer = Callers(
                Row(Recycle, "src/Cli/Main.cs"), Row(Recycle, "src/Cli/Main.cs"), Row(Recycle, "src/Cli/Other.cs"),
                Row(Recycle, "src/Cli/Third.cs"), Row(Recycle, "src/Cli/Fourth.cs")),
        };
        var page = Page(server);
        page.AnchorText = Question;

        await page.Submit(Token);

        var read = Assert.Single(server.FileCallersReads);
        Assert.Equal(Repo, read.Repo);   // one call, the top five paths
        Assert.Equal(files.Take(5), read.Paths);
        Assert.Equal(["src/Cli/Main.cs", "src/Cli/Other.cs", "src/Cli/Third.cs", "src/Cli/Fourth.cs"], page.AnswerFiles[0].CalledFrom);   // each caller file once
        Assert.Equal("Called from 4 outside files: Main.cs, Other.cs, Third.cs and 1 more", page.AnswerFiles[0].CalledFromText);
        Assert.Empty(page.AnswerFiles[1].CalledFrom);
        Assert.False(page.AnswerFiles[1].HasCallers);
    }

    [Fact]
    public async Task A_failed_callers_read_leaves_the_files_list_intact()
    {
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(Recycle, Pane), LensesAnswer = Lenses(withRepo: true) };   // no scripted answer: the read is refused
        var page = Page(server);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.Equal([Recycle, Pane], page.AnswerFiles.Select(f => f.Path).ToList());
        Assert.All(page.AnswerFiles, f => Assert.Empty(f.CalledFrom));
        Assert.False(page.HasProblem);
        _ = Assert.Single(server.FileCallersReads);
    }

    [Fact]
    public async Task No_repo_means_no_callers_read()
    {
        var server = new FakeSindriApi { QueryAnswer = _ => LaneRecycleAnswer(Recycle, Pane), LensesAnswer = Lenses(withRepo: false), FileCallersAnswer = Callers(Row(Recycle, "src/Cli/Main.cs")) };
        var page = Page(server);
        page.AnchorText = Question;

        await page.Submit(Token);

        Assert.Empty(server.FileCallersReads);
        Assert.All(page.AnswerFiles, f => Assert.Empty(f.CalledFrom));
    }
}
