using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Worktrees;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>A worktree whose remove is still running (#5663): its row says so, offers no Remove, and goes when the remove has ended, with no event to say it did.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesRemovingTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly DateTimeOffset _since = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private readonly FakeSindriApi _server = new();
    private readonly FakeTimeProvider _clock = new(_since);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // what the server reads of a tree git is half way through deleting
    private static Ui.Aw.Sindri.Contracts.Worktrees.WorktreeView Removing => Wt.Tracked("wt_b", "going", dirty: true) with { RemovingSince = _since };

    private async Task<WorktreesPageViewModel> Shown()
    {
        var page = new WorktreesPageViewModel(_server, _clock);
        await page.Connected(_url, Token);
        page.SetShown(shown: true);
        await page.CatchUp;
        return page;
    }

    [Fact]
    public async Task A_row_being_removed_says_so_and_offers_no_Remove()
    {
        _server.SeedWorktrees(Removing with { Missing = true, Reclaimable = true, NotRead = true });

        var page = await Shown();
        var row = Assert.Single(page.Rows);
        row.AskRemove();

        Assert.Equal(("Being removed", true, false, false), (row.DirtyText, row.IsDirty, row.IsMissing, row.IsReclaimable));
        Assert.Equal((false, false, null, string.Empty), (row.CanRemove, row.IsConfirming, row.DirtyTip, page.NotReadText));
        Assert.Contains("Being removed", row.AccessibleName, StringComparison.Ordinal);
        Assert.DoesNotContain("Uncommitted changes", row.AccessibleName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_row_goes_when_the_remove_has_ended_without_an_event()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "stays"), Removing);
        var page = await Shown();

        _server.SeedWorktrees(Wt.Tracked("wt_a", "stays"));
        _clock.Advance(TimeSpan.FromSeconds(2));
        await page.Reread;

        Assert.Equal(["stays"], page.Rows.Select(static r => r.TitleText), StringComparer.Ordinal);
        Assert.Equal(["list", "list"], _server.WorktreeCallLog);
    }

    [Fact]
    public async Task A_read_that_changes_nothing_keeps_the_same_rows_while_a_remove_runs()
    {
        _server.SeedWorktrees(Removing);
        var page = await Shown();
        var row = Assert.Single(page.Rows);

        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Same(row, Assert.Single(page.Rows));
        Assert.Equal(["list", "list"], _server.WorktreeCallLog);
    }

    [Fact]
    public async Task A_hidden_page_stops_reading()
    {
        _server.SeedWorktrees(Removing);
        var page = await Shown();

        page.SetShown(shown: false);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await page.Reread;
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(["list"], _server.WorktreeCallLog);
    }
}
