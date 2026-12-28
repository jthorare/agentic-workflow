using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The Worktrees page's sweep: the dry run first, then Confirm, Keep or Esc; one call at a time; the result said politely; and the banners of a refusal.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesSweepTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<WorktreesPageViewModel> Shown()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true), Wt.Tracked("wt_b", "fix/done", reclaimable: true), Wt.Tracked("wt_c", "fix/old", reclaimable: true));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        return page;
    }

    [Fact]
    public async Task Sweep_runs_the_dry_run_first_and_asks_with_what_would_go()
    {
        var page = await Shown();

        await page.AskSweep(Token);

        Assert.Equal(["list", "sweep dry"], _server.WorktreeCallLog);   // nothing was removed
        Assert.Equal((SweepPhase.Asking, true, false, "Sweep"), (page.Phase, page.IsSweepAsking, page.IsSweepBusy, page.SweepText));
        Assert.Equal("Remove 2 clean, merged worktrees? Their branches stay.", page.SweepAskText);
        Assert.Equal(["fix/done · /wt/fix/done", "fix/old · /wt/fix/old"], page.SweepCandidates);
        Assert.Equal(3, page.Rows.Count);
    }

    [Fact]
    public async Task Confirm_sweeps_reads_again_and_says_the_result_politely()
    {
        var page = await Shown();
        await page.AskSweep(Token);

        await page.ConfirmSweep(Token);

        Assert.Equal(["list", "sweep dry", "sweep apply", "list"], _server.WorktreeCallLog);
        Assert.Equal("boards/ui", Assert.Single(page.Rows).TitleText);
        Assert.Equal((SweepPhase.Idle, "Removed 2 worktrees.", "Removed 2 worktrees.", true, false), (page.Phase, page.NoteText, page.Announcement, page.IsAnnouncing, page.HasError));
    }

    [Fact]
    public async Task Keep_backs_out_sends_nothing_and_returns_focus_to_Sweep()
    {
        var page = await Shown();
        var focused = 0;
        page.FocusRequested += (_, _) => focused++;
        await page.AskSweep(Token);

        page.KeepSweep();

        Assert.Equal(["list", "sweep dry"], _server.WorktreeCallLog);
        Assert.Equal((SweepPhase.Idle, false, 1, null), (page.Phase, page.IsSweepAsking, focused, page.FocusTarget));
        Assert.Equal(3, page.Rows.Count);
    }

    [Fact]
    public async Task Esc_backs_out_of_the_sweep_question_and_is_not_spent_when_nothing_asks()
    {
        var page = await Shown();
        Assert.False(page.Escape());
        await page.AskSweep(Token);

        Assert.True(page.Escape());

        Assert.Equal((SweepPhase.Idle, 2), (page.Phase, _server.WorktreeCallLog.Count));
        await page.ConfirmSweep(Token);   // the question is gone: Confirm sends nothing
        Assert.DoesNotContain("sweep apply", _server.WorktreeCallLog, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_dry_run_that_finds_nothing_says_so_and_asks_nothing()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);

        await page.AskSweep(Token);

        Assert.Equal((SweepPhase.Idle, Labels.WorktreeSweepNothing, Labels.WorktreeSweepNothing, true), (page.Phase, page.NoteText, page.Announcement, page.IsAnnouncing));
    }

    [Fact]
    public async Task A_second_press_while_the_dry_run_is_on_its_way_sends_nothing()
    {
        var page = await Shown();
        var gate = _server.SweepGate = new TaskCompletionSource();

        var first = page.AskSweep(Token);
        Assert.Equal((SweepPhase.Checking, true, Labels.WorktreeSweepChecking), (page.Phase, page.IsSweepBusy, page.SweepText));
        var second = page.AskSweep(Token);
        gate.SetResult();
        await Task.WhenAll(first, second);

        _ = Assert.Single(_server.WorktreeCallLog, c => string.Equals(c, "sweep dry", StringComparison.Ordinal));
    }

    [Fact]
    public async Task While_sweeping_the_button_says_Sweeping_and_a_second_confirm_or_press_sends_nothing()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        var gate = _server.SweepGate = new TaskCompletionSource();

        var first = page.ConfirmSweep(Token);
        Assert.Equal((SweepPhase.Sweeping, true, false, "Sweeping…", "Sweeping…"), (page.Phase, page.IsSweepBusy, page.IsSweepAsking, page.SweepText, page.SweepName));
        var second = page.ConfirmSweep(Token);
        var third = page.AskSweep(Token);
        gate.SetResult();
        await Task.WhenAll(first, second, third);

        _ = Assert.Single(_server.WorktreeCallLog, c => string.Equals(c, "sweep apply", StringComparison.Ordinal));
        _ = Assert.Single(_server.WorktreeCallLog, c => string.Equals(c, "sweep dry", StringComparison.Ordinal));
        Assert.Equal((SweepPhase.Idle, "Sweep"), (page.Phase, page.SweepText));
    }

    [Fact]
    public async Task A_refused_sweep_shows_the_SND_AUTH_002_banner_and_keeps_the_rows()
    {
        var page = await Shown();
        _server.SweepWorktreesError = new Error("SND-AUTH-002", ErrorKind.Forbidden, "sweeping worktrees is for the person: run 'sindri worktree sweep' in a terminal");

        await page.AskSweep(Token);

        Assert.Equal((SweepPhase.Idle, true, "SND-AUTH-002"), (page.Phase, page.HasError, page.ErrorCode));
        Assert.Equal("Sindri refused this: the caller is not allowed to do it. Sweeping worktrees is for the person: run 'sindri worktree sweep' in a terminal · SND-AUTH-002", page.ErrorText);
        Assert.Equal((3, page.ErrorText, true), (page.Rows.Count, page.Announcement, page.IsAnnouncing));
    }

    [Fact]
    public async Task A_sweep_that_met_a_worktree_turned_dirty_shows_the_SND_WT_004_banner_and_what_went()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        _server.SweepKeeps = ["wt_c"];

        await page.ConfirmSweep(Token);

        Assert.Equal(("Removed 1 worktree. Kept 1.", "SND-WT-004"), (page.NoteText, page.ErrorCode));
        Assert.Equal(
            "Left as they are: these worktrees have uncommitted, untracked, ignored or unpushed work. wt_c: /wt/fix/old has changes and was left as it is · SND-WT-004",
            page.ErrorText);
        Assert.Equal(["boards/ui", "fix/old"], page.Rows.Select(r => r.TitleText), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_new_sweep_clears_the_last_banner_and_note()
    {
        var page = await Shown();
        _server.SweepWorktreesError = new Error("SND-AUTH-002", ErrorKind.Forbidden, "not for this caller");
        await page.AskSweep(Token);
        _server.SweepWorktreesError = null;

        await page.AskSweep(Token);

        Assert.Equal((false, string.Empty, SweepPhase.Asking), (page.HasError, page.ErrorCode, page.Phase));
    }
}
