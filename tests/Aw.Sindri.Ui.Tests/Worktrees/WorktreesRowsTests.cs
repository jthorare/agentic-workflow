using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The rows across re-reads and removes (#5214): an unchanged row stays the same object, a late read is dropped, and a remove on its way says so and can't be answered again.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesRowsTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorktreesPageViewModel> Shown()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"), Wt.Tracked("wt_b", "two", reclaimable: true));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        return page;
    }

    [Fact]
    public async Task A_read_replaces_only_the_rows_that_changed()
    {
        var page = await Shown();
        var (one, two) = (page.Rows[0], page.Rows[1]);
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"), Wt.Tracked("wt_b", "two", dirty: true));

        await page.Refresh(_url, Token);

        Assert.Same(one, page.Rows[0]);
        Assert.NotSame(two, page.Rows[1]);
    }

    [Fact]
    public async Task An_older_read_that_ends_late_is_dropped()
    {
        var page = await Shown();
        var gate = _server.ListWorktreesGate = new TaskCompletionSource();
        var older = page.Refresh(_url, Token);
        _server.ListWorktreesGate = null;
        await page.Refresh(_url, Token);

        _server.ListWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");
        gate.SetResult();
        await older;

        Assert.False(page.ShowRetry);
    }

    [Fact]
    public async Task A_remove_on_its_way_says_so_and_cannot_be_answered_again()
    {
        var page = await Shown();
        var gate = _server.RemoveWorktreeGate = new TaskCompletionSource();
        var row = page.Rows[0];
        row.AskRemove();
        var sent = row.ConfirmRemove(Token);

        await row.ConfirmRemove(Token);

        Assert.Equal((true, false, Labels.WorktreeRemovingNow), (row.IsConfirming, row.CanConfirm, row.ConfirmButtonText));
        Assert.False(page.Escape());
        gate.SetResult();
        await sent;
    }

    [Fact]
    public async Task Esc_closes_the_focused_rows_question_before_the_sweeps()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        var row = page.Rows[0];
        row.AskRemove();

        Assert.True(page.Escape(row));

        Assert.Equal((false, SweepPhase.Asking), (row.IsConfirming, page.Phase));
    }

    [Fact]
    public async Task A_remove_that_worked_is_said_even_when_the_next_read_fails()
    {
        var page = await Shown();
        var row = page.Rows[0];
        row.AskRemove();
        _server.ListWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer");

        await row.ConfirmRemove(Token);

        Assert.Equal(("Removed one.", true), (page.Announcement, page.IsAnnouncing));
    }

    [Fact]
    public async Task A_refused_remove_reads_the_list_again()
    {
        var page = await Shown();
        _server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/wt/one has changes");
        page.Rows[0].AskRemove();

        await page.Rows[0].ConfirmRemove(Token);

        Assert.Equal(["list", "remove wt_a", "list"], _server.WorktreeCallLog);
    }

    [Fact]
    public async Task A_remove_with_nothing_answering_shows_its_banner()
    {
        var page = await Shown();
        _server.GoDown();
        page.Rows[0].AskRemove();

        await page.Rows[0].ConfirmRemove(Token);

        Assert.StartsWith("SND-UI-", page.ErrorCode, StringComparison.Ordinal);
    }
}
