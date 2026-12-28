using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The Worktrees page's per-row Remove: it asks first, sends once, moves focus to the row that took the removed row's place, and shows the refusal's banner.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesRemoveTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorktreesPageViewModel> Shown()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"), Wt.Tracked("wt_b", "two"), Wt.Tracked("wt_c", "three"), Wt.Orphan("scratch"));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        return page;
    }

    [Fact]
    public async Task Remove_asks_first_naming_the_worktree_then_sends_and_reloads()
    {
        var page = await Shown();
        var row = page.Rows[1];

        row.AskRemove();

        Assert.Equal((true, false, "Remove the worktree two? Its branch stays."), (row.IsConfirming, row.ShowActions, row.ConfirmText));
        Assert.Equal(["list"], _server.WorktreeCallLog);   // asking sends nothing
        await row.ConfirmRemove(Token);
        Assert.Equal(["list", "remove wt_b", "list"], _server.WorktreeCallLog);
        Assert.Equal(["one", "three", "scratch"], page.Rows.Select(r => r.TitleText), StringComparer.Ordinal);
        Assert.Equal(("Removed two.", "Removed two.", true), (page.NoteText, page.Announcement, page.IsAnnouncing));
    }

    [Fact]
    public async Task After_a_remove_focus_goes_to_the_row_that_took_its_place()
    {
        var page = await Shown();
        var focused = 0;
        page.FocusRequested += (_, _) => focused++;
        var row = page.Rows[1];
        row.AskRemove();

        await row.ConfirmRemove(Token);

        Assert.Equal((1, "three"), (focused, page.FocusTarget?.TitleText));
        Assert.Same(page.Rows[1], page.FocusTarget);
    }

    [Fact]
    public async Task After_the_last_row_is_removed_focus_goes_to_the_new_last_row()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"), Wt.Tracked("wt_b", "two"));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        var last = page.Rows[1];
        last.AskRemove();

        await last.ConfirmRemove(Token);

        Assert.Equal("one", page.FocusTarget?.TitleText);
    }

    [Fact]
    public async Task After_the_only_row_is_removed_focus_goes_to_the_Sweep_button()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "one"));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        var focused = 0;
        page.FocusRequested += (_, _) => focused++;
        var row = Assert.Single(page.Rows);
        row.AskRemove();

        await row.ConfirmRemove(Token);

        Assert.Equal((1, null, true), (focused, page.FocusTarget, page.IsEmpty));
    }

    [Fact]
    public async Task Keep_backs_out_and_sends_nothing()
    {
        var page = await Shown();
        var row = page.Rows[0];
        row.AskRemove();

        row.Keep();
        await row.ConfirmRemove(Token);   // the question is gone: Confirm sends nothing

        Assert.Equal((false, true), (row.IsConfirming, row.ShowActions));
        Assert.Equal(["list"], _server.WorktreeCallLog);
    }

    [Fact]
    public async Task Esc_backs_out_of_a_rows_question_and_keeps_focus_on_that_row()
    {
        var page = await Shown();
        var row = page.Rows[2];
        row.AskRemove();

        Assert.True(page.Escape());

        Assert.False(row.IsConfirming);
        Assert.Same(row, page.FocusTarget);
        Assert.Equal(["list"], _server.WorktreeCallLog);
    }

    [Fact]
    public async Task A_worktree_with_changes_stays_and_shows_the_SND_WT_004_banner()
    {
        var page = await Shown();
        _server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/wt/one has changes and was left as it is:\n M notes.txt\n?? draft.txt");
        var row = page.Rows[0];
        row.AskRemove();

        await row.ConfirmRemove(Token);

        Assert.Equal((true, "SND-WT-004", 4, false), (page.HasError, page.ErrorCode, page.Rows.Count, row.IsConfirming));
        Assert.Equal(
            "Left as it is: the worktree has uncommitted, untracked or unpushed work. Commit or push it, then try again. /wt/one has changes and was left as it is:\n M notes.txt\n?? draft.txt · SND-WT-004",
            page.ErrorText);
        Assert.Equal((page.ErrorText, true, string.Empty), (page.Announcement, page.IsAnnouncing, page.NoteText));
        Assert.Same(row, page.FocusTarget);   // the row is still there: focus stays on it
    }

    [Fact]
    public async Task A_refused_remove_shows_the_SND_AUTH_002_banner()
    {
        var page = await Shown();
        _server.RemoveWorktreeError = new Error("SND-AUTH-002", ErrorKind.Forbidden, "wt_a was made by another session");
        var row = page.Rows[0];
        row.AskRemove();

        await row.ConfirmRemove(Token);

        Assert.Equal((true, "SND-AUTH-002", 4), (page.HasError, page.ErrorCode, page.Rows.Count));
        Assert.Equal("Sindri refused this: the caller is not allowed to do it. wt_a was made by another session · SND-AUTH-002", page.ErrorText);
    }

    [Fact]
    public async Task Another_failure_shows_its_lead_and_reason()
    {
        var page = await Shown();
        _server.RemoveWorktreeError = new Error("SND-WT-007", ErrorKind.Conflict, "pid 42 still works in /wt/one; end it first");
        var row = page.Rows[0];
        row.AskRemove();

        await row.ConfirmRemove(Token);

        Assert.Equal(("Couldn't remove the worktree. Pid 42 still works in /wt/one; end it first · SND-WT-007", "SND-WT-007"), (page.ErrorText, page.ErrorCode));
    }

    [Fact]
    public async Task A_remove_that_works_clears_the_last_banner()
    {
        var page = await Shown();
        _server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/wt/one has changes");
        page.Rows[0].AskRemove();
        await page.Rows[0].ConfirmRemove(Token);
        _server.RemoveWorktreeError = null;

        page.Rows[1].AskRemove();
        await page.Rows[1].ConfirmRemove(Token);

        Assert.Equal((false, string.Empty, "Removed two."), (page.HasError, page.ErrorCode, page.NoteText));
    }

    [Fact]
    public async Task The_same_row_confirmed_twice_sends_one_remove()
    {
        var page = await Shown();
        var gate = _server.RemoveWorktreeGate = new TaskCompletionSource();
        var row = page.Rows[0];
        row.AskRemove();

        var sent = row.ConfirmRemove(Token);
        var again = row.ConfirmRemove(Token);
        gate.SetResult();
        await Task.WhenAll(sent, again);

        _ = Assert.Single(_server.WorktreeCallLog, c => string.Equals(c, "remove wt_a", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_worktree_nobody_tracks_has_no_Remove()
    {
        var page = await Shown();
        var orphan = page.Rows[3];

        orphan.AskRemove();
        await orphan.ConfirmRemove(Token);

        Assert.Equal((false, false), (orphan.CanRemove, orphan.IsConfirming));
        Assert.Equal(["list"], _server.WorktreeCallLog);
    }

    [Fact]
    public async Task A_row_that_asks_still_asks_after_the_list_is_read_again()
    {
        var page = await Shown();
        page.Rows[1].AskRemove();

        await page.Refresh(_url, Token);

        Assert.Equal([false, true, false, false], page.Rows.Select(r => r.IsConfirming));
    }

    [Fact]
    public async Task A_read_during_a_refused_remove_does_not_ask_again()
    {
        var page = await Shown();
        var gate = _server.RemoveWorktreeGate = new TaskCompletionSource();
        _server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/wt/one has changes");
        page.Rows[0].AskRemove();

        var removing = page.Rows[0].ConfirmRemove(Token);
        await page.Refresh(_url, Token);   // an event's re-read lands while the remove is on its way
        gate.SetResult();
        await removing;

        Assert.Equal((true, "SND-WT-004"), (page.HasError, page.ErrorCode));
        Assert.Equal([false, false, false, false], page.Rows.Select(r => r.IsConfirming));
    }
}
