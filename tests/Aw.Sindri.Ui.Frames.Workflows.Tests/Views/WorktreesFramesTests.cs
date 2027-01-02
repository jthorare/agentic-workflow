using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Worktrees;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Worktrees;
using Aw.Sindri.Ui.Views.Worktrees;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Key frames for the Worktrees page at 1440 and 900 px wide, hosted directly: tracked and untracked rows with the cap at 12/12, the sweep's inline question, the SND-WT-004 banner, the empty page and a failed read. Saved under frames/ as worktrees-*.png.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorktreesFramesTests : FrameHost
{
    private const string Prefix = "worktrees-";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private async Task OnPage(double width, Action<FakeSindriApi> seed, Func<Window, WorktreesPageViewModel, FakeSindriApi, Task> body)
    {
        await OnUi(async () =>
        {
            var server = new FakeSindriApi();
            seed(server);
            var page = new WorktreesPageViewModel(server);
            await page.Refresh(_url, Token);
            var window = new Window { Width = width, Height = 900, Content = new ScrollViewer { Content = new WorktreesPage { DataContext = page } } };
            window.Show();
            try
            {
                Settle(window);
                await body(window, page, server);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static WorktreeView Tracked(int n, bool dirty = false, bool reclaimable = false)
    {
        var lane = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return new("wt_" + lane.PadLeft(12, '0'), "/home/owner/repos/aw-wt/agentic-workflow/boards-lane-" + lane, "agentic-workflow", "boards/lane-" + lane, "git_worktree", reclaimable, Tracked: true, dirty, Merged: reclaimable, Missing: false, "human:owner");
    }

    // Twelve tracked worktrees of one repo (the cap), two of them reclaimable and one dirty with a bound session, a PR and a size; then one nobody tracks.
    private static void WithRows(FakeSindriApi server)
    {
        server.WorktreeCap = 12;
        server.SeedWorktrees(
        [
            Tracked(1, dirty: true) with { Session = "claude-code/s1", PrState = "open", DiskBytes = 1_288_490_188 },
            Tracked(2, reclaimable: true) with { PrState = "merged", DiskBytes = 734_003_200 },
            Tracked(3, reclaimable: true),
            .. Enumerable.Range(4, 9).Select(n => Tracked(n)),
            new WorktreeView(WorktreeId: null, "/home/owner/repos/agentic-workflow/.claude/worktrees/scratch", "agentic-workflow", string.Empty, string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty),
        ]);
    }

    private static string At(string name, double width) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name}-{width}");

    [Theory]
    [InlineData(1440)]
    [InlineData(900)]
    public Task Tracked_and_untracked_rows_under_the_cap_banner(double width) => OnPage(width, WithRows, (window, page, _) =>
    {
        Assert.Equal("12 tracked · 1 untracked", Named<TextBlock>(window, "WorktreesHead").Text);
        Assert.True(Visible(window, "WorktreesCap"));
        Assert.True(page.IsAtCap);
        Assert.False(Visible(window, "WorktreesSweepAsk"));
        Frame(window, At("list", width), Prefix);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(1440)]
    [InlineData(900)]
    public Task The_sweep_question_after_its_dry_run(double width) => OnPage(width, WithRows, (window, _, _) =>
    {
        Named<Button>(window, "WorktreesSweep").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.True(Visible(window, "WorktreesSweepAsk"));
        Frame(window, At("sweep-ask", width), Prefix);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_banner_of_a_worktree_left_as_it_is() => OnPage(1440, WithRows, async (window, page, server) =>
    {
        server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/home/owner/repos/aw-wt/agentic-workflow/boards-lane-1 has changes and was left as it is:\n M notes.txt");
        page.Rows[0].AskRemove();
        await page.Rows[0].ConfirmRemove(Token);
        Settle(window);

        Assert.True(Visible(window, "WorktreesError"));
        Frame(window, "dirty-banner", Prefix);
    });

    [Fact]
    public Task The_empty_page() => OnPage(1440, _ => { }, (window, _, _) =>
    {
        Assert.True(Visible(window, "WorktreesEmptyName"));
        Frame(window, "empty", Prefix);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_failed_read_with_Try_again() => OnPage(1440, server => server.ListWorktreesError = new Error("SND-UI-002", ErrorKind.Unavailable, "no answer"), (window, _, _) =>
    {
        Assert.True(Visible(window, "WorktreesRetry"));
        Frame(window, "failed", Prefix);
        return Task.CompletedTask;
    });
}
