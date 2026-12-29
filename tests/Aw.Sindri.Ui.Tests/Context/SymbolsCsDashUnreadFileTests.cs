using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// A .cs dash means "the answer has no symbols for this path". The answer never says the index read the file: the server drops every file with no symbols,
/// so an empty file, a file the index skipped and a file added after the index's commit all look the same.
/// The hover may say what the index holds, never that the file is empty, and it says nothing when the index is at another commit or the file's own row is not ok (#4586).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsCsDashUnreadFileTests
{
    private const string GraphOff = "C#, TypeScript and JavaScript names come from the index. Other languages need the code graph, which is off for this repo (index.graph.enabled in the profile).";

    private const string AMethod = """{"path":"src/tabs/A.cs","symbols":[{"ref":"r1","name":"Run","kind":"method","path":"src/tabs/A.cs","startLine":1,"endLine":2,"signature":null,"exported":true}],"commit":"7c3e1a2","asOfCommit":null,"state":"ok"}""";

    // A catching-up index answers "ok" while it is at another commit: the file may be newer than the index.
    [Fact]
    public async Task A_cs_dash_of_an_index_at_another_commit_gets_no_hover()
    {
        var map = await Loaded(["A.cs", "Empty.cs"], reason: "catching-up", asOfCommit: "1234567", asOfMismatch: true, AMethod);

        var empty = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/Empty.cs", StringComparison.Ordinal));

        Assert.Equal("—", empty.SymbolsText);
        var silent = empty.SymbolsTip is null;
        Assert.True(silent, $"the dash of Empty.cs says \"{empty.SymbolsTip}\", but the index is from commit 7c3e1a2 and the map from 1234567, so the dash proves nothing and gets no hover");
    }

    [Fact]
    public async Task A_cs_dash_whose_own_row_is_not_ok_gets_no_hover()
    {
        var map = await Loaded(["A.cs", "Empty.cs"], reason: null, asOfCommit: null, asOfMismatch: false, AMethod, """{"path":"src/tabs/Empty.cs","symbols":[],"commit":"7c3e1a2","asOfCommit":"1234567","state":"stale"}""");

        var empty = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/Empty.cs", StringComparison.Ordinal));

        Assert.Equal("—", empty.SymbolsText);
        var silent = empty.SymbolsTip is null;
        Assert.True(silent, $"the dash of Empty.cs says \"{empty.SymbolsTip}\", but the file's own row is stale, so the dash proves nothing and gets no hover");
    }

    [Fact]
    public async Task A_cs_dash_at_a_matching_commit_never_says_the_file_is_empty()
    {
        var map = await Loaded(["A.cs", "Empty.cs"], reason: null, asOfCommit: null, asOfMismatch: false, AMethod);

        var empty = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/Empty.cs", StringComparison.Ordinal));
        var tip = empty.SymbolsTip;

        Assert.True(tip is null || tip.Contains("index", StringComparison.OrdinalIgnoreCase), $"the dash of Empty.cs says \"{tip}\", but the index may have skipped the file, so the hover may only say what the index holds");
    }

    // Guard: a file the index's parsers do not read keeps the graph sentence on its dash.
    [Fact]
    public async Task A_ts_dash_keeps_the_graph_sentence_with_the_graph_off()
    {
        var map = await Loaded(["A.cs", "Old.py"], reason: "graph-off", asOfCommit: null, asOfMismatch: false, AMethod);

        var old = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/Old.py", StringComparison.Ordinal));

        Assert.Equal("—", old.SymbolsText);
        Assert.Equal(GraphOff, old.SymbolsTip);
    }

    // The file map of src/tabs/ with a symbols answer at state ok and commit 7c3e1a2; asOfCommit and asOfMismatch say whether the map is at another commit.
    private static async Task<FileMapViewModel> Loaded(string[] names, string? reason, string? asOfCommit, bool asOfMismatch, params string[] files)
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
            ["files"] = new JsonArray([.. files.Select(static f => JsonNode.Parse(f))]),
        };
        var api = new FakeSindriApi { FileMapAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString()) };
        var map = new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        await map.Load("src/tabs/", TestContext.Current.CancellationToken);
        return map;
    }
}
