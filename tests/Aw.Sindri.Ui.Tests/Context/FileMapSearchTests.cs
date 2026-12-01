using System.Globalization;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Controls;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Context;

/// <summary>The Files view's one filter searches every path of the repo, not just the folder shown (#3675): the server answers, each hit shows its full path with the directory dimmed, and clearing the filter goes back to the folder.</summary>
[Lane(TestLane.Unit)]
public sealed class FileMapSearchTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Entry(string path) => new()
    {
        ["name"] = path[(path.LastIndexOf('/') + 1)..],
        ["path"] = path,
        ["type"] = "file",
        ["status"] = "unmapped",
        ["files"] = 1,
        ["features"] = new JsonArray(),
        ["intent"] = null,
    };

    // The folder body the fake serves: src/tabs/ holds two files; the filter answers from every file of the pretend repo.
    private static (FileMapViewModel Files, FakeSindriApi Api, FakeTimeProvider Clock) Open(params string[] repoFiles)
    {
        var body = (JsonObject)GoldenFiles.Node("context-filemap", "src-tabs");
        var folder = new JsonArray(Entry("src/tabs/TabManager.ts"), Entry("src/tabs/Pinned.ts"));
        var everything = (JsonObject)body.DeepClone();
        everything["entries"] = new JsonArray([.. repoFiles.Select(f => (JsonNode)Entry(f))]);
        body["entries"] = folder;
        var api = new FakeSindriApi
        {
            FileMapResponder = q => string.IsNullOrEmpty(q.Filter) ? FilteredFileMap.Over(body)(q) : FilteredFileMap.Hits(everything, q.Filter),
        };
        var clipboard = new FakeClipboard();
        var clock = new FakeTimeProvider(A.Noon);
        return (new FileMapViewModel(new ContextPorts(api, () => new Uri("http://127.0.0.1:1/"), clipboard, clock, new CatalogViewModel(clipboard, clock), _ => { })), api, clock);
    }

    private static async Task Settled(FileMapViewModel files, int runs)
    {
        for (var i = 0; i < 500 && files.FilterRuns < runs; i++)
        {
            await Task.Delay(10, Token);
        }

        Assert.Equal(runs, files.FilterRuns);
    }

    private static async Task Search(FileMapViewModel files, FakeTimeProvider clock, string text, int run)
    {
        files.FilterText = text;
        clock.Advance(FileMapViewModel.FilterDelay);
        await Settled(files, run);
    }

    [Fact]
    public async Task A_filter_asks_the_server_for_every_path_of_the_repo_not_the_folder_shown()
    {
        var (files, api, clock) = Open("src/tabs/TabManager.ts", "docs/tabs-notes.md", "README.md", "src/layout/SplitPane.ts");
        await files.Load("src/tabs/", Token);

        await Search(files, clock, "TAB", run: 1);

        var asked = api.FileMapQueries[^1];
        Assert.Equal(("TAB", (string?)null), (asked.Filter, asked.Path));
        Assert.Equal(["src/tabs/TabManager.ts", "docs/tabs-notes.md"], files.Rows.Select(r => r.Path));
    }

    [Fact]
    public async Task A_hit_shows_its_directory_apart_from_its_name_and_a_file_at_the_top_has_no_directory()
    {
        var (files, _, clock) = Open("docs/guides/tabs-notes.md", "tabs.md");
        await files.Load("src/tabs/", Token);

        await Search(files, clock, "tabs", run: 1);

        Assert.Equal([("docs/guides/", "tabs-notes.md"), (string.Empty, "tabs.md")], files.Rows.Select(r => (r.DirectoryText, r.Name)));
    }

    [Fact]
    public async Task The_count_line_says_how_many_of_the_repos_files_match()
    {
        var (files, _, clock) = Open("src/tabs/TabManager.ts", "docs/tabs-notes.md", "README.md");
        await files.Load("src/tabs/", Token);

        await Search(files, clock, "tab", run: 1);

        Assert.Equal("2 of 22,214 files", files.ShownTotalsText);
    }

    [Fact]
    public async Task A_filter_with_no_hit_says_so_and_the_count_line_says_none_of_the_repos_files()
    {
        var (files, _, clock) = Open("README.md");
        await files.Load("src/tabs/", Token);

        await Search(files, clock, "zzzz", run: 1);

        Assert.Equal((true, false, "0 of 22,214 files"), (files.IsNoMatch, files.IsEmptyFolder, files.ShownTotalsText));
    }

    [Fact]
    public async Task Clearing_the_filter_goes_back_to_the_folder_where_it_was()
    {
        var (files, _, clock) = Open("docs/tabs-notes.md");
        await files.Load("src/tabs/", Token);
        await Search(files, clock, "tab", run: 1);

        await Search(files, clock, string.Empty, run: 2);

        Assert.Equal(["src/tabs/TabManager.ts", "src/tabs/Pinned.ts"], files.Rows.Select(r => r.Path));
        Assert.Equal(("src/tabs/", files.TotalsText), (files.Crumbs[^1].Path, files.ShownTotalsText));
    }

    [Fact]
    public async Task Typing_in_a_burst_asks_the_server_once()
    {
        var (files, api, clock) = Open("docs/tabs-notes.md");
        await files.Load("src/tabs/", Token);

        foreach (var text in new[] { "t", "ta", "tab" })
        {
            files.FilterText = text;
            clock.Advance(TimeSpan.FromMilliseconds(50));
        }

        clock.Advance(FileMapViewModel.FilterDelay);
        await Settled(files, 1);

        Assert.Equal(["tab"], api.FileMapQueries.Where(q => !string.IsNullOrEmpty(q.Filter)).Select(q => q.Filter));
    }

    [Fact]
    public async Task More_matches_than_the_server_sends_say_so_in_the_note()
    {
        var (files, _, clock) = Open([.. Enumerable.Range(0, 300).Select(i => string.Create(CultureInfo.InvariantCulture, $"gen/f{i}.ts"))]);
        await files.Load("src/tabs/", Token);

        await Search(files, clock, "gen/f", run: 1);

        Assert.Equal((200, "300 of 22,214 files", "Showing the first 200 of 300 matches."), (files.Rows.Count, files.ShownTotalsText, files.Note));
    }
}
