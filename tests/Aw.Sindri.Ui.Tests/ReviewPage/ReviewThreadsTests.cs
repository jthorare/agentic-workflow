using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>The review threads at their lines and in the conversation panel (#2980).</summary>
[Lane(TestLane.Unit)]
public sealed class ReviewThreadsTests
{
    private const string File = "src/Api/A/A.Core/X.cs";

    private readonly ReviewPageFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Thread(string id, int line, bool resolved = false, bool outdated = false) => new()
    {
        ["id"] = id,
        ["path"] = File,
        ["line"] = line,
        ["resolved"] = resolved,
        ["outdated"] = outdated,
        ["comments"] = new JsonArray(
            new JsonObject { ["author"] = "kim-dev", ["body"] = "Why " + id + "?", ["at"] = "2026-12-18T18:00:00Z" },
            new JsonObject { ["author"] = "me", ["body"] = "Because.", ["at"] = "2026-12-18T19:00:00Z" }),
    };

    private static void Threads(JsonNode page, params JsonObject[] threads) =>
        page["panels"]!.AsArray().Single(static p => (string?)p!["id"] == "conversation")!["data"] = new JsonObject { ["threads"] = new JsonArray([.. threads]) };

    private Task<ReviewPageViewModel> Opened(params JsonObject[] threads) => _f.Opened("full", page => Threads(page, threads), Token);

    private static IReadOnlyList<ReviewThreadViewModel> Listed(ReviewPageViewModel page) =>
        page.Panels.Single(static p => string.Equals(p.Id, "conversation", StringComparison.Ordinal)).Threads;

    private static string[] Drawn(ReviewPageViewModel page) =>
        [.. page.Diff.Rows.Select(static (r, i) => (Row: r, At: i)).Where(static p => p.Row is ReviewDiffThreadRow)
            .Select(p => Above(page, p.At) + " " + ((ReviewDiffThreadRow)p.Row).Thread.Id)];

    private static string Above(ReviewPageViewModel page, int at)
    {
        while (page.Diff.Rows[at] is not ReviewDiffLineRow)
        {
            at--;
        }

        return ((ReviewDiffLineRow)page.Diff.Rows[at]).Line.Key;
    }

    [Fact]
    public async Task A_thread_stands_under_its_line_and_in_the_list_with_every_comment()
    {
        var page = await Opened(Thread("t1", 12), Thread("t2", 12));

        Assert.Equal([File + ":+12 t1", File + ":+12 t2"], Drawn(page), StringComparer.Ordinal);
        Assert.Equal(["t1", "t2"], Listed(page).Select(static t => t.Id), StringComparer.Ordinal);
        Assert.Equal([("kim-dev", "Why t1?"), ("me", "Because.")], Listed(page)[0].Comments.Select(static c => (c.Author, c.Body)));
        Assert.Same(Listed(page)[0], page.Diff.Rows.OfType<ReviewDiffThreadRow>().First().Thread);
    }

    [Fact]
    public async Task A_comment_on_a_removed_line_stands_under_that_line_and_not_under_the_new_one_with_its_number()
    {
        var plain = await Opened();
        var removed = plain.Diff.Rows.OfType<ReviewDiffLineRow>().Select(static r => r.Line).First(static l => l.IsRemoved && l.Key.StartsWith(File, StringComparison.Ordinal));
        var thread = Thread("left", removed.OldNumber!.Value);
        thread["oldSide"] = true;

        var page = await Opened(thread);

        Assert.Equal([removed.Key + " left"], Drawn(page), StringComparer.Ordinal);
        Assert.EndsWith("(removed line)", Listed(page)[0].Where, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_files_header_counts_its_threads_also_the_ones_that_are_not_drawn()
    {
        var page = await Opened(Thread("t1", 12), Thread("old", 12, outdated: true));

        var file = page.Diff.Groups.SelectMany(static g => g.Files).Single(static f => string.Equals(f.Path, File, StringComparison.Ordinal));
        Assert.Equal("2 threads", file.ThreadsNote);
    }

    [Fact]
    public async Task An_outdated_thread_is_marked_and_stands_in_the_list_only()
    {
        var page = await Opened(Thread("old", 12, outdated: true));

        Assert.Empty(Drawn(page));
        Assert.Equal(("Outdated", true), (Listed(page)[0].StateText, Listed(page)[0].IsExpanded));
    }

    [Fact]
    public async Task A_resolved_thread_starts_folded_and_says_who_began_it()
    {
        var page = await Opened(Thread("done", 12, resolved: true));

        var thread = Assert.Single(Listed(page));
        Assert.Equal(("Resolved", false, "kim-dev · 2 comments", "Show"), (thread.StateText, thread.IsExpanded, thread.Summary, thread.ToggleText));
        Assert.Contains("Resolved", thread.AutomationName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_newer_read_keeps_what_the_person_opened_and_the_row_at_its_line()
    {
        var page = await Opened(Thread("done", 12, resolved: true));
        var thread = Listed(page)[0];
        thread.Toggle();

        _f.Serve("full");
        var newer = JsonNode.Parse(_f.Server.ReviewPageAnswer.Body)!;
        Threads(newer, Thread("done", 12, resolved: true), Thread("new", 12));
        _f.Serve(newer);
        await page.Open(ReviewPageFixture.Url, ReviewPageFixture.Repo, ReviewPageFixture.Number, Token);

        Assert.Same(thread, Listed(page)[0]);
        Assert.True(thread.IsExpanded);
        Assert.Equal([File + ":+12 done", File + ":+12 new"], Drawn(page), StringComparer.Ordinal);
    }
}
