using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>
/// Why the symbols column is empty is a sentence, so it gets the note line under the table, never the column heading: at 1000 and
/// 1280 wide the heading cut it short (#3996). The bare dash cell says it on hover.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsReasonRoomTests
{
    private const string GraphOff = "C#, TypeScript and JavaScript names come from the index. Other languages need the code graph, which is off for this repo (index.graph.enabled in the profile).";
    private static readonly string[] _files = ["pinned.py", "tab_manager.py"];

    [Fact]
    public async Task Graph_off_with_no_rows_keeps_the_heading_short_and_says_why_under_the_table()
    {
        var map = await Loaded("""{"state":"ok","reason":"graph-off","items":[],"commit":"7c3e1a2","files":[]}""");

        Assert.Equal("Symbols · from 7c3e1a2", map.SymbolsHeading);
        Assert.Equal(GraphOff, map.Note);   // #3862: a whole sentence stands alone; "Symbols · C# names come from ..." read as a fragment
    }

    [Fact]
    public async Task Graph_off_at_another_commit_names_both_commits_then_says_why_in_its_own_sentence()
    {
        var map = await Loaded("""{"state":"ok","reason":"graph-off","items":[],"commit":"7c3e1a2","asOfCommit":"1234567","asOfMismatch":true,"files":[]}""");

        Assert.Equal("Symbols · from 7c3e1a2, not 1234567. " + GraphOff, map.Note);
    }

    [Fact]
    public async Task Graph_on_with_no_rows_says_none_in_these_files_under_the_table()
    {
        var map = await Loaded("""{"state":"ok","reason":null,"items":[],"commit":"7c3e1a2","files":[]}""");

        Assert.Equal("Symbols · from 7c3e1a2", map.SymbolsHeading);
        Assert.Equal("Symbols · none in these files", map.Note);
    }

    [Fact]
    public async Task A_dash_cell_with_the_graph_off_names_the_reason_on_hover()
    {
        var map = await Loaded("""{"state":"ok","reason":"graph-off","items":[],"commit":"7c3e1a2","files":[]}""");

        var file = map.Rows.First(static r => r.IsFile);

        Assert.Equal(("—", GraphOff), (file.SymbolsText, file.SymbolsTip));
    }

    [Fact]
    public async Task A_mixed_folder_with_the_graph_off_says_why_under_the_table_for_its_dash_rows()
    {
        var map = await Loaded("""{"state":"ok","reason":"graph-off","items":[],"commit":"7c3e1a2","files":[{"path":"src/tabs/Other.cs","symbols":[{"ref":"r1","name":"Run","kind":"method","path":"src/tabs/Other.cs","startLine":1,"endLine":2,"signature":null,"exported":true}],"commit":"7c3e1a2","asOfCommit":null,"state":"ok"}]}""");

        Assert.Equal(GraphOff, map.Note);
    }

    [Fact]
    public async Task A_mixed_folder_with_the_graph_down_says_why_under_the_table_for_its_dash_rows()
    {
        var map = await Loaded("""{"state":"ok","reason":"graph-unavailable","items":[],"commit":"7c3e1a2","files":[{"path":"src/tabs/Other.cs","symbols":[{"ref":"r1","name":"Run","kind":"method","path":"src/tabs/Other.cs","startLine":1,"endLine":2,"signature":null,"exported":true}],"commit":"7c3e1a2","asOfCommit":null,"state":"ok"}]}""");

        Assert.Contains("did not build", map.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_with_names_has_no_hover_reason()
    {
        var map = await Loaded("""{"state":"ok","reason":"graph-off","items":[],"commit":"7c3e1a2","files":[{"path":"src/tabs/tab_manager.py","symbols":[{"ref":"r1","name":"open","kind":"method","path":"src/tabs/tab_manager.py","startLine":1,"endLine":2,"signature":null,"exported":true}],"commit":"7c3e1a2","asOfCommit":null,"state":"ok"}]}""");

        var file = map.Rows.First(static r => string.Equals(r.Path, "src/tabs/tab_manager.py", StringComparison.Ordinal));

        Assert.Equal(("open", null), (file.SymbolsText, file.SymbolsTip));
        Assert.Equal(GraphOff, map.Note);
    }

    [Fact]
    public async Task An_index_at_another_commit_keeps_the_heading_short_and_names_both_commits_under_the_table()
    {
        var map = await Loaded("""{"state":"ok","reason":null,"items":[],"commit":"7c3e1a2","asOfCommit":"1234567","asOfMismatch":true,"files":[]}""");

        Assert.Equal("Symbols · from 7c3e1a2", map.SymbolsHeading);
        Assert.Equal("Symbols · from 7c3e1a2, not 1234567", map.Note);   // #4707: no "none in these files", the index may predate the files
    }

    private static async Task<FileMapViewModel> Loaded(string symbols)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        var body = GoldenFiles.Node("context-filemap", "src-tabs");
        // The golden's files are all TypeScript, which the index parses itself: the graph sentence needs files of another language.
        body["entries"] = new JsonArray([.. _files.Select(static n => JsonNode.Parse($$"""{"name":"{{n}}","path":"src/tabs/{{n}}","type":"file","status":"unmapped","files":1,"features":[],"intent":null}"""))]);
        body["symbols"] = JsonNode.Parse(symbols);
        var api = new FakeSindriApi { FileMapAnswer = new RouteAnswer(HttpStatusCode.OK, body.ToJsonString()) };
        var map = new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { }));
        await map.Load("src/tabs/", TestContext.Current.CancellationToken);
        return map;
    }
}
