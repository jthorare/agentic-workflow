using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// Every note line under the Files table for a symbols answer with no rows, over each answer the client can see (top state, reason, commit mismatch)
/// and each kind of folder (.cs only, mixed, no .cs, folders only). "none in these files" is a claim about the files, and only an index
/// at the map's commit read them: the note says it only when the state is ok and the commits match (#4707).
/// It covers both places that write the words: the graph-on empty reason and the .cs-only folder with the graph off or down.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsNoteFilesClaimTests
{
    private const string Claim = "none in these files";

    private const string CsOnly = "cs-only";

    private const string Mixed = "mixed";

    private const string NoCs = "no-cs";

    private const string FoldersOnly = "folders-only";

    // The top state words the file map serves (SymbolsCaption reads the same three).
    private static readonly string[] _states = ["ok", "stale", "unavailable"];

    private static readonly string?[] _reasons = [null, "graph-off", "graph-unavailable", "catching-up"];

    private static readonly bool[] _mismatches = [false, true];

    private static readonly string[] _folders = [CsOnly, Mixed, NoCs, FoldersOnly];

    public static TheoryData<string, string?, bool, string> Answers => Rows(_folders);

    public static TheoryData<string, string?, bool, string> CsOnlyAnswers => Rows([CsOnly]);

    [Theory]
    [MemberData(nameof(Answers))]
    public async Task The_note_says_none_in_these_files_only_when_the_index_is_at_the_maps_commit(string state, string? reason, bool asOfMismatch, string folder)
    {
        var map = await Loaded(state, reason, asOfMismatch, folder);

        var claims = map.Note.Contains(Claim, StringComparison.Ordinal);

        Assert.True(!claims || IndexReadTheseFiles(state, asOfMismatch), $"state {state}, reason {reason ?? "none"}, mismatch {asOfMismatch}, folder {folder}: the note is \"{map.Note}\", but the index is not at the map's commit, so it may not say what is in the files");
    }

    // A folder of only .cs files never gets the graph sentence, so with no rows its note is the claim or nothing about the files: the claim shows exactly when the index read them.
    [Theory]
    [MemberData(nameof(CsOnlyAnswers))]
    public async Task The_note_of_a_cs_only_folder_says_none_in_these_files_exactly_when_the_index_is_at_the_maps_commit(string state, string? reason, bool asOfMismatch, string folder)
    {
        var map = await Loaded(state, reason, asOfMismatch, folder);

        var claims = map.Note.Contains(Claim, StringComparison.Ordinal);

        var expected = IndexReadTheseFiles(state, asOfMismatch);
        Assert.True(expected == claims, $"state {state}, reason {reason ?? "none"}, mismatch {asOfMismatch}, folder {folder}: the note is \"{map.Note}\", expected {(expected ? "\"" + Claim + "\"" : "no claim about the files")}");
    }

    private static TheoryData<string, string?, bool, string> Rows(string[] folders)
    {
        var data = new TheoryData<string, string?, bool, string>();
        foreach (var state in _states)
        {
            foreach (var reason in _reasons)
            {
                AddRows(data, state, reason, folders);
            }
        }

        return data;
    }

    private static void AddRows(TheoryData<string, string?, bool, string> data, string state, string? reason, string[] folders)
    {
        foreach (var mismatch in _mismatches)
        {
            foreach (var folder in folders)
            {
                data.Add(state, reason, mismatch, folder);
            }
        }
    }

    // The only answer whose "no rows" is a fact about the files listed: top state ok and both at one commit.
    private static bool IndexReadTheseFiles(string state, bool asOfMismatch) =>
        string.Equals(state, "ok", StringComparison.Ordinal) && !asOfMismatch;

    // The entries of each kind of folder; a name that ends in "/" is a folder.
    private static string[] Names(string folder) => folder switch
    {
        CsOnly => ["A.cs", "B.cs"],
        Mixed => ["A.cs", "Old.ts"],
        NoCs => ["Old.ts", "New.ts"],
        _ => ["sub/"],
    };

    private static JsonNode? Entry(string name)
    {
        var type = name.EndsWith('/') ? "dir" : "file";
        var bare = name.TrimEnd('/');
        return JsonNode.Parse($$"""{"name":"{{bare}}","path":"src/tabs/{{name}}","type":"{{type}}","status":"unmapped","files":1,"features":[],"intent":null}""");
    }

    // The file map of src/tabs/ with a symbols answer at commit 7c3e1a2 that has no rows; a mismatch puts the map at 1234567.
    private static async Task<FileMapViewModel> Loaded(string state, string? reason, bool asOfMismatch, string folder)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var body = GoldenFiles.Node("context-filemap", "src-tabs");
        body["entries"] = new JsonArray([.. Names(folder).Select(static n => Entry(n))]);
        body["symbols"] = new JsonObject
        {
            ["state"] = state,
            ["reason"] = reason,
            ["items"] = new JsonArray(),
            ["commit"] = "7c3e1a2",
            ["asOfCommit"] = asOfMismatch ? "1234567" : null,
            ["asOfMismatch"] = asOfMismatch,
            ["files"] = new JsonArray(),
        };
        var api = new FakeSindriApi { FileMapAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString()) };
        var map = new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        await map.Load("src/tabs/", TestContext.Current.CancellationToken);
        return map;
    }
}
