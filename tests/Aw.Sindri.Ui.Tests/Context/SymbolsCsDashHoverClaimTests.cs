using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// Every hover of a .cs file's symbols cell, over each answer the client can see (top state, reason, commit mismatch, the file's own row).
/// The answer never says the index read the file, so the hover is a claim about the index, never about the file,
/// and it shows only when the index is at the map's commit and the file's own row, if it has one, is ok (#4586).
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsCsDashHoverClaimTests
{
    private const string AMethod = """{"path":"src/tabs/A.cs","symbols":[{"ref":"r1","name":"Run","kind":"method","path":"src/tabs/A.cs","startLine":1,"endLine":2,"signature":null,"exported":true}],"commit":"7c3e1a2","asOfCommit":null,"state":"ok"}""";

    private const string RowAbsent = "absent";

    private const string RowOk = "ok";

    private const string RowStale = "stale";

    // The top state words the file map serves (SymbolsCaption reads the same three).
    private static readonly string[] _states = ["ok", "stale", "unavailable"];

    private static readonly string?[] _reasons = [null, "graph-off", "graph-unavailable", "catching-up"];

    private static readonly bool[] _mismatches = [false, true];

    // Empty.cs has no row, or a row with no symbols whose own state is ok or stale.
    private static readonly string[] _ownRows = [RowAbsent, RowOk, RowStale];

    public static TheoryData<string, string?, bool, string> Answers
    {
        get
        {
            var data = new TheoryData<string, string?, bool, string>();
            foreach (var state in _states)
            {
                foreach (var reason in _reasons)
                {
                    AddRows(data, state, reason);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task A_cs_hover_shows_only_when_the_index_is_at_the_maps_commit_and_the_files_row_is_ok(string state, string? reason, bool asOfMismatch, string ownRow)
    {
        var map = await Loaded(state, reason, asOfMismatch, Files(ownRow));

        var tip = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/Empty.cs", StringComparison.Ordinal)).SymbolsTip;

        var expected = IndexAnswersForTheFile(state, asOfMismatch, ownRow);
        var shown = tip is not null;
        Assert.True(expected == shown, $"state {state}, reason {reason ?? "none"}, mismatch {asOfMismatch}, own row {ownRow}: the hover of Empty.cs is \"{tip}\", expected {(expected ? "the index sentence" : "no hover")}");
    }

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task A_cs_hover_names_the_index_and_never_says_what_is_in_the_file(string state, string? reason, bool asOfMismatch, string ownRow)
    {
        var map = await Loaded(state, reason, asOfMismatch, Files(ownRow));

        var tip = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/Empty.cs", StringComparison.Ordinal)).SymbolsTip;

        Assert.True(tip is null || IsAboutTheIndex(tip), $"state {state}, reason {reason ?? "none"}, mismatch {asOfMismatch}, own row {ownRow}: the hover of Empty.cs is \"{tip}\", but the index may have skipped the file, so the hover may only say what the index holds");
    }

    private static void AddRows(TheoryData<string, string?, bool, string> data, string state, string? reason)
    {
        foreach (var mismatch in _mismatches)
        {
            foreach (var ownRow in _ownRows)
            {
                data.Add(state, reason, mismatch, ownRow);
            }
        }
    }

    // The only answer that lets the dash say something: top state ok, both at one commit, and no row of the file's own that says otherwise.
    private static bool IndexAnswersForTheFile(string state, bool asOfMismatch, string ownRow) =>
        string.Equals(state, "ok", StringComparison.Ordinal) && !asOfMismatch && !string.Equals(ownRow, RowStale, StringComparison.Ordinal);

    private static bool IsAboutTheIndex(string tip) =>
        tip.Contains("index", StringComparison.OrdinalIgnoreCase) && !tip.Contains("in this file", StringComparison.OrdinalIgnoreCase);

    private static string[] Files(string ownRow) => string.Equals(ownRow, RowAbsent, StringComparison.Ordinal)
        ? [AMethod]
        : [AMethod, $$"""{"path":"src/tabs/Empty.cs","symbols":[],"commit":"7c3e1a2","asOfCommit":null,"state":"{{ownRow}}"}"""];

    // The file map of src/tabs/ (A.cs and Empty.cs) with a symbols answer at commit 7c3e1a2; a mismatch puts the map at 1234567.
    private static async Task<FileMapViewModel> Loaded(string state, string? reason, bool asOfMismatch, string[] files)
    {
        string[] names = ["A.cs", "Empty.cs"];
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var body = GoldenFiles.Node("context-filemap", "src-tabs");
        body["entries"] = new JsonArray([.. names.Select(static n => JsonNode.Parse($$"""{"name":"{{n}}","path":"src/tabs/{{n}}","type":"file","status":"unmapped","files":1,"features":[],"intent":null}"""))]);
        body["symbols"] = new JsonObject
        {
            ["state"] = state,
            ["reason"] = reason,
            ["items"] = new JsonArray(),
            ["commit"] = "7c3e1a2",
            ["asOfCommit"] = asOfMismatch ? "1234567" : null,
            ["asOfMismatch"] = asOfMismatch,
            ["files"] = new JsonArray([.. files.Select(static f => JsonNode.Parse(f))]),
        };
        var api = new FakeSindriApi { FileMapAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString()) };
        var map = new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        await map.Load("src/tabs/", TestContext.Current.CancellationToken);
        return map;
    }
}
