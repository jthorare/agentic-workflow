using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// An index from another commit may predate the files shown, so "no rows" proves nothing about them.
/// Under a commit mismatch the note line under the table names both commits and makes no claim about the files: no "none in these files" (#4707).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsNoteCommitMismatchTests
{
    private const string GraphOff = "C#, TypeScript and JavaScript names come from the index. Other languages need the code graph, which is off for this repo (index.graph.enabled in the profile).";

    private const string BothCommits = "Symbols · from 7c3e1a2, not 1234567";

    [Fact]
    public async Task The_note_of_an_index_at_another_commit_makes_no_claim_about_the_files()
    {
        var map = await Loaded(["A.cs", "B.cs"], reason: null, asOfCommit: "1234567", asOfMismatch: true);

        Assert.Equal(BothCommits, map.Note);
    }

    // A folder of only .cs files gets no graph sentence, and the words that take its place may not claim anything either.
    [Fact]
    public async Task The_note_of_a_cs_only_folder_with_the_graph_off_at_another_commit_makes_no_claim_about_the_files()
    {
        var map = await Loaded(["A.cs", "B.cs"], reason: "graph-off", asOfCommit: "1234567", asOfMismatch: true);

        Assert.Equal(BothCommits, map.Note);
    }

    // Guard: an index at the map's commit read these files, so its "no rows" is a fact about them.
    [Fact]
    public async Task The_note_of_an_index_at_the_map_commit_keeps_none_in_these_files()
    {
        var map = await Loaded(["A.cs", "B.cs"], reason: null, asOfCommit: null, asOfMismatch: false);

        Assert.Equal("Symbols · none in these files", map.Note);
    }

    // Guard: the graph sentence says why a .py file has no names at any commit, so it stays after the commits.
    [Fact]
    public async Task The_note_of_a_mixed_folder_with_the_graph_off_at_another_commit_keeps_the_graph_sentence()
    {
        var map = await Loaded(["A.cs", "Old.py"], reason: "graph-off", asOfCommit: "1234567", asOfMismatch: true);

        Assert.Equal(BothCommits + ". " + GraphOff, map.Note);
    }

    // The file map of src/tabs/ with a symbols answer at state ok and commit 7c3e1a2 that has no rows; asOfCommit and asOfMismatch say whether the map is at another commit.
    private static async Task<FileMapViewModel> Loaded(string[] names, string? reason, string? asOfCommit, bool asOfMismatch)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var body = GoldenFiles.Node("context-filemap", "src-tabs");
        body["entries"] = new JsonArray([.. names.Select(static n => JsonNode.Parse($$"""{"name":"{{n}}","path":"src/tabs/{{n}}","type":"file","status":"unmapped","files":1,"features":[],"intent":null}"""))]);
        body["symbols"] = new JsonObject
        {
            ["state"] = "ok",
            ["reason"] = reason,
            ["items"] = new JsonArray(),
            ["commit"] = "7c3e1a2",
            ["asOfCommit"] = asOfCommit,
            ["asOfMismatch"] = asOfMismatch,
            ["files"] = new JsonArray(),
        };
        var api = new FakeSindriApi { FileMapAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString()) };
        var map = new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        await map.Load("src/tabs/", TestContext.Current.CancellationToken);
        return map;
    }
}
