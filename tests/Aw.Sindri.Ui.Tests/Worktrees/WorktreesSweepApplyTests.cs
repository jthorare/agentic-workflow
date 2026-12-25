using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>What Confirm does with the sweep's question (#5214): it removes what was listed, names every worktree it left, and leaves the page usable when it fails or is hidden.</summary>
[Lane(TestLane.Unit)]
public sealed class WorktreesSweepApplyTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WorktreeView Done(string id, string branch) => Wt.Tracked(id, branch, reclaimable: true);

    private async Task<WorktreesPageViewModel> Shown()
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true), Done("wt_b", "fix/done"), Done("wt_c", "fix/old"));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        return page;
    }

    [Fact]
    public async Task Confirm_removes_only_what_the_question_listed()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        _server.SeedWorktrees(Done("wt_b", "fix/done"), Done("wt_c", "fix/old"), Done("wt_d", "fix/later"));

        await page.ConfirmSweep(Token);

        Assert.Equal(["wt_b", "wt_c"], _server.SweptIds!, StringComparer.Ordinal);
        Assert.Equal(["fix/later"], page.Rows.Select(static r => r.TitleText), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Every_worktree_left_is_named_with_its_code()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        _server.SweepSkips = [new SweepSkipView("wt_c", "SND-WT-007", "pid 42 still works in /wt/fix/old")];

        await page.ConfirmSweep(Token);

        Assert.Equal("SND-WT-007", page.ErrorCode);
        Assert.Contains("wt_c: pid 42 still works in /wt/fix/old · SND-WT-007", page.ErrorText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Confirm_clears_a_banner_left_while_the_page_asked()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        _server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/wt/boards/ui has changes");
        page.Rows[0].AskRemove();
        await page.Rows[0].ConfirmRemove(Token);

        await page.ConfirmSweep(Token);

        Assert.Equal((false, string.Empty), (page.HasError, page.ErrorCode));
    }

    [Fact]
    public async Task A_failed_sweep_reads_the_list_again()
    {
        var page = await Shown();
        await page.AskSweep(Token);
        _server.SweepWorktreesError = new Error("SND-WT-007", ErrorKind.Conflict, "another remove is at work");

        await page.ConfirmSweep(Token);

        Assert.Equal(["list", "sweep dry", "sweep apply", "list"], _server.WorktreeCallLog);
        Assert.Equal((true, "SND-WT-007", SweepPhase.Idle), (page.HasError, page.ErrorCode, page.Phase));
    }

    [Fact]
    public async Task A_dry_run_that_throws_leaves_Sweep_pressable()
    {
        var page = await Shown();
        var gate = _server.SweepGate = new TaskCompletionSource();
        var asked = page.AskSweep(Token);

        gate.SetException(new InvalidOperationException("boom"));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => asked);

        Assert.Equal(SweepPhase.Idle, page.Phase);
    }

    [Fact]
    public async Task Hiding_the_page_takes_the_sweep_question_back()
    {
        var page = await Shown();
        page.SetShown(shown: true);
        await page.CatchUp;
        await page.AskSweep(Token);

        page.SetShown(shown: false);

        Assert.Equal((SweepPhase.Idle, false), (page.Phase, page.IsSweepAsking));
    }
}
