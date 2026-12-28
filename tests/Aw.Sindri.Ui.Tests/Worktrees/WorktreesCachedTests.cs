using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Worktrees;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>#6005: rows that come from the server's memory say when they were read, are read again while pending, and are read fresh before a removal is asked about.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesCachedTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly DateTimeOffset _now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(_now);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorktreesPageViewModel> Shown()
    {
        var page = new WorktreesPageViewModel(_server, _clock);
        await page.Connected(_url, Token);
        page.SetShown(shown: true);
        await page.CatchUp;
        return page;
    }

    [Fact]
    public async Task A_row_from_memory_says_when_it_was_read_and_one_without_does_not()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "old") with { ReadAt = _now.AddMinutes(-5) }, Wt.Tracked("wt_b", "fresh"));

        var page = await Shown();

        Assert.StartsWith("Read ", page.Rows[0].ReadText, StringComparison.Ordinal);
        Assert.Equal(string.Empty, page.Rows[1].ReadText);
    }

    [Fact]
    public async Task A_pending_row_says_it_is_being_read_and_is_read_again_without_an_event()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "new", dirty: true) with { NotRead = true, Pending = true });
        var page = await Shown();
        Assert.Equal(("Reading…", string.Empty), (page.Rows[0].DirtyText, page.NotReadText));

        _server.SeedWorktrees(Wt.Tracked("wt_a", "new") with { ReadAt = _now });
        _clock.Advance(TimeSpan.FromSeconds(2));
        await page.Reread;

        Assert.False(page.Rows[0].IsDirty);
    }

    [Fact]
    public async Task Remove_reads_the_repo_fresh_and_asks_on_what_it_says()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "old") with { ReadAt = _now.AddHours(-1) });
        var page = await Shown();
        _server.FreshWorktrees = [Wt.Tracked("wt_a", "old", dirty: true)];

        await page.Rows[0].Ask(Token);

        Assert.Equal((true, true, true), (page.Rows[0].IsDirty, page.Rows[0].IsConfirming, _server.WorktreeCallLog.Contains("read aw", StringComparer.Ordinal)));
    }

    [Fact]
    public async Task A_list_read_that_ends_during_the_fresh_read_leaves_the_question_on_that_trees_row()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "first"), Wt.Tracked("wt_b", "second"));
        var page = await Shown();
        _server.ReadWorktreesGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pressed = page.Rows[1];
        var asking = pressed.Ask(Token);

        await page.Refresh(_url, Token);   // the page's own read ends first
        Assert.Same(pressed, page.Rows[1]);   // and the tree keeps its row (issue 7118)
        _server.ReadWorktreesGate.SetResult();
        await asking;

        Assert.Equal((false, true, "wt_b"), (page.Rows[0].IsConfirming, page.Rows[1].IsConfirming, page.Rows[1].View.WorktreeId));
        Assert.Same(page.Rows[1], page.FocusTarget);
    }

    [Fact]
    public async Task Remove_asks_nothing_when_the_fresh_read_fails()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "old"));
        var page = await Shown();
        _server.ReadWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");

        await page.Rows[0].Ask(Token);

        Assert.Equal((false, true), (page.Rows[0].IsConfirming, page.HasError));
    }
}
