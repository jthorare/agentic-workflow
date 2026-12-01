using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>The follow-ups of the symbols note (#4044): both notes show while a filter reads pages, the mismatch note drops the sha the heading holds, and a dash's reason is read aloud.</summary>
[Lane(TestLane.Unit)]
public sealed class SymbolsNoteFollowUpTests
{
    private const string GraphOff = "C# names come from the index. Other languages need the code graph, which is off for this repo (index.graph.enabled in the profile).";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_symbols_note_stays_while_a_filter_still_reads_pages_and_the_partial_note_comes_under_it()
    {
        var api = new FakeSindriApi { FileMapResponder = static q => Answer(["A.cs", "B.cs"], reason: null, "1234567", mismatch: true, next: q.Cursor is null ? "src/tabs/B.cs" : null) };
        var (map, clock) = Build(api);
        await map.Load("src/tabs/", Token);
        api.FileMapGate = new TaskCompletionSource();

        map.FilterText = "A";
        clock.Advance(FileMapViewModel.FilterDelay);
        await Until(() => api.FileMapQueries.Count == 2);

        var lines = map.Note.Split('\n');
        Assert.Equal("Symbols · not 1234567", lines[0]);
        Assert.StartsWith("Still reading this folder", lines[^1], StringComparison.Ordinal);
        Assert.Equal(2, lines.Length);
        api.FileMapGate.SetResult();
    }

    [Fact]
    public async Task The_mismatch_note_does_not_repeat_the_commit_the_heading_holds()
    {
        var api = new FakeSindriApi { FileMapAnswer = Answer(["A.cs", "B.cs"], reason: null, "1234567", mismatch: true, next: null) };
        var (map, _) = Build(api);

        await map.Load("src/tabs/", Token);

        Assert.Equal("Symbols · from 7c3e1a2", map.SymbolsHeading);
        Assert.Equal("Symbols · not 1234567", map.Note);
    }

    [Fact]
    public async Task A_dash_with_a_graph_reason_says_it_in_the_row_name_a_screen_reader_reads()
    {
        var api = new FakeSindriApi { FileMapAnswer = Answer(["Old.ts"], reason: "graph-off", asOf: null, mismatch: false, next: null) };
        var (map, _) = Build(api);

        await map.Load("src/tabs/", Token);

        var row = map.Rows[0];
        Assert.Equal(GraphOff, row.SymbolsTip);
        Assert.Contains(GraphOff, row.AutomationName, StringComparison.Ordinal);
    }

    private static (FileMapViewModel Map, FakeTimeProvider Clock) Build(FakeSindriApi api)
    {
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return (new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { })), clock);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.True(done());
    }

    private static RouteAnswer Answer(string[] names, string? reason, string? asOf, bool mismatch, string? next)
    {
        var body = GoldenFiles.Node("context-filemap", "src-tabs");
        body["entries"] = new JsonArray([.. names.Select(static n => JsonNode.Parse($$"""{"name":"{{n}}","path":"src/tabs/{{n}}","type":"file","status":"unmapped","files":1,"features":[],"intent":null}"""))]);
        body["nextCursor"] = next;
        body["total"] = next is null ? names.Length : names.Length + 1;
        body["symbols"] = new JsonObject
        {
            ["state"] = "ok",
            ["reason"] = reason,
            ["items"] = new JsonArray(),
            ["commit"] = "7c3e1a2",
            ["asOfCommit"] = asOf,
            ["asOfMismatch"] = mismatch,
            ["files"] = new JsonArray(),
        };
        return new RouteAnswer(HttpStatusCode.OK, body.ToJsonString());
    }
}
