using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Worktrees;
using Aw.Sindri.Ui.Views.Worktrees;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The Worktrees page in a window: each row a ListItem read by its summary, the sweep's inline question with Confirm, Keep and Esc, the banners, and where focus lands after a remove.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorktreesPageViewTests : FrameHost
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private async Task OnPage(Func<Window, WorktreesPageViewModel, Task> body) => await OnUi(async () =>
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true), Wt.Tracked("wt_b", "fix/done", reclaimable: true), Wt.Tracked("wt_c", "fix/old", reclaimable: true), Wt.Orphan("scratch"));
        var page = new WorktreesPageViewModel(_server);
        await page.Refresh(_url, Token);
        var window = new Window { Width = 1200, Height = 900, Content = new ScrollViewer { Content = new WorktreesPage { DataContext = page } } };
        window.Show();
        try
        {
            Settle(window);
            await body(window, page);
        }
        finally
        {
            window.Close();
        }
    });

    private static void Click(Control control) => control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static List<Border> Frames(Window window) =>
        [.. window.GetVisualDescendants().OfType<Border>().Where(b => string.Equals(b.Name, "WorktreeFrame", StringComparison.Ordinal))];

    private static T In<T>(Border frame, string name)
        where T : Control => frame.GetVisualDescendants().OfType<T>().First(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    [Fact]
    public Task Each_row_is_a_list_item_read_by_its_summary() => OnPage((window, _) =>
    {
        var frames = Frames(window);

        Assert.Equal(4, frames.Count);
        Assert.Equal("boards/ui, aw, Tracked · git, Uncommitted changes, /wt/boards/ui", Heard.Name(frames[0]));
        Assert.Equal("scratch, aw, Untracked · .claude/worktrees, /repos/aw/.claude/worktrees/scratch", Heard.Name(frames[3]));
        Assert.All(frames, frame =>
        {
            Assert.Equal(AutomationControlType.ListItem, ControlAutomationPeer.CreatePeerForElement(frame).GetAutomationControlType());
            Assert.True(frame.Focusable);
        });
        Assert.Equal("3 tracked · 1 untracked", Named<TextBlock>(window, "WorktreesHead").Text);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_row_that_was_not_read_carries_its_reason_and_Try_again_reads_the_list_again() => OnPage(async (window, page) =>
    {
        Assert.False(Named<WrapPanel>(window, "WorktreesNotRead").IsEffectivelyVisible);
        Assert.Null(ToolTip.GetTip(In<Border>(Frames(window)[0], "WorktreeDirtyBadge")));

        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui", dirty: true) with { NotRead = true }, Wt.Tracked("wt_b", "fix/done"));
        await page.Refresh(_url, Token);
        Settle(window);

        var row = Frames(window)[0];
        Assert.Equal(page.Rows[0].DirtyTip, ToolTip.GetTip(In<Border>(row, "WorktreeDirtyBadge")));
        Assert.Equal(page.Rows[0].DirtyTip, AutomationProperties.GetHelpText(row));
        Assert.True(Named<WrapPanel>(window, "WorktreesNotRead").IsEffectivelyVisible);
        Assert.Equal("1 worktree was not read in time. Sindri treats it as having changes.", Named<TextBlock>(window, "WorktreesNotReadText").Text);

        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui"), Wt.Tracked("wt_b", "fix/done"));
        Click(Named<Button>(window, "WorktreesReadAgain"));
        Settle(window);

        Assert.False(Named<WrapPanel>(window, "WorktreesNotRead").IsEffectivelyVisible);
        Assert.False(In<Border>(Frames(window)[0], "WorktreeDirtyBadge").IsEffectivelyVisible);
    });

    [Fact]
    public Task The_dirty_badge_shows_only_on_a_dirty_row_and_an_untracked_row_has_no_Remove() => OnPage((window, _) =>
    {
        var frames = Frames(window);

        Assert.True(In<Border>(frames[0], "WorktreeDirtyBadge").IsEffectivelyVisible);
        Assert.False(In<Border>(frames[1], "WorktreeDirtyBadge").IsEffectivelyVisible);
        Assert.True(In<Border>(frames[1], "WorktreeReclaimableBadge").IsEffectivelyVisible);
        Assert.True(In<Button>(frames[0], "WorktreeRemove").IsEffectivelyVisible);
        Assert.False(In<Button>(frames[3], "WorktreeRemove").IsEffectivelyVisible);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Open_in_Rex_is_disabled_and_says_why_when_no_session_is_bound() => OnPage((window, _) =>
    {
        var open = In<Button>(Frames(window)[0], "WorktreeOpenInRex");

        Assert.False(open.IsEffectivelyEnabled);
        Assert.Equal("Open in Rex boards/ui. No session is bound to this worktree", Heard.Name(open));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Sweep_shows_the_dry_run_inline_and_Keep_hides_it() => OnPage((window, _) =>
    {
        Assert.False(Visible(window, "WorktreesSweepAsk"));

        Click(Named<Button>(window, "WorktreesSweep"));
        Settle(window);

        Assert.True(Visible(window, "WorktreesSweepAsk"));
        Assert.Equal("Remove 2 clean, merged worktrees? Their branches stay.", Named<TextBlock>(window, "WorktreesSweepAskText").Text);
        Assert.Equal(("Confirm the sweep", "Keep every worktree"), (Heard.Name(Named<Button>(window, "WorktreesSweepConfirm")), Heard.Name(Named<Button>(window, "WorktreesSweepKeep"))));

        Click(Named<Button>(window, "WorktreesSweepKeep"));
        Settle(window);

        Assert.False(Visible(window, "WorktreesSweepAsk"));
        Assert.Equal(4, Frames(window).Count);
        Assert.DoesNotContain("sweep apply", _server.WorktreeCallLog, StringComparer.Ordinal);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Esc_backs_out_of_the_sweep_question() => OnPage((window, page) =>
    {
        var sweep = Named<Button>(window, "WorktreesSweep");
        Click(sweep);
        Settle(window);
        var key = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = sweep };

        sweep.RaiseEvent(key);
        Settle(window);

        Assert.True(key.Handled);
        Assert.Equal((SweepPhase.Idle, false), (page.Phase, Visible(window, "WorktreesSweepAsk")));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Confirm_sweeps_and_the_live_region_says_the_result_politely() => OnPage(async (window, page) =>
    {
        Click(Named<Button>(window, "WorktreesSweep"));
        Settle(window);
        var live = Named<TextBlock>(window, "WorktreesLive");
        Assert.Equal(AutomationLiveSetting.Off, AutomationProperties.GetLiveSetting(live));   // nothing to say yet

        Click(Named<Button>(window, "WorktreesSweepConfirm"));
        await Until(window, () => page.Phase == SweepPhase.Idle && page.HasNote);

        Assert.Equal(("Removed 2 worktrees.", AutomationLiveSetting.Polite), (live.Text, AutomationProperties.GetLiveSetting(live)));
        Assert.Equal("Removed 2 worktrees.", Named<TextBlock>(window, "WorktreesNote").Text);
        Assert.Equal(2, Frames(window).Count);
        Assert.False(Visible(window, "WorktreesSweepAsk"));
    });

    [Fact]
    public Task After_a_remove_focus_lands_on_the_row_that_took_its_place() => OnPage(async (window, page) =>
    {
        var second = Frames(window)[1];
        Click(In<Button>(second, "WorktreeRemove"));
        Settle(window);
        Assert.True(In<WrapPanel>(second, "WorktreeConfirm").IsEffectivelyVisible);
        Assert.Equal("Remove now fix/done", Heard.Name(In<Button>(second, "WorktreeRemoveConfirm")));

        Click(In<Button>(second, "WorktreeRemoveConfirm"));
        await Until(window, () => page.Rows.Count == 3 && window.FocusManager?.GetFocusedElement() is Border focus && string.Equals(focus.Name, "WorktreeFrame", StringComparison.Ordinal));

        var focused = Assert.IsType<Border>(window.FocusManager?.GetFocusedElement());
        Assert.Same(page.Rows[1], focused.DataContext);
        Assert.Equal("fix/old", page.Rows[1].TitleText);
    });

    [Fact]
    public Task A_dirty_worktree_stays_and_the_banner_names_SND_WT_004() => OnPage(async (window, page) =>
    {
        _server.RemoveWorktreeError = new Error("SND-WT-004", ErrorKind.Conflict, "/wt/boards/ui has changes and was left as it is");
        var first = Frames(window)[0];
        Click(In<Button>(first, "WorktreeRemove"));
        Settle(window);
        Assert.False(Visible(window, "WorktreesError"));

        Click(In<Button>(first, "WorktreeRemoveConfirm"));
        await Until(window, () => page.HasError);

        Assert.True(Visible(window, "WorktreesError"));
        Assert.Contains("SND-WT-004", Named<TextBlock>(window, "WorktreesErrorText").Text, StringComparison.Ordinal);
        Assert.Equal(page.ErrorText, Heard.Name(Named<Border>(window, "WorktreesError")));
        Assert.Equal(4, Frames(window).Count);
    });

    [Fact]
    public Task A_refused_sweep_shows_the_SND_AUTH_002_banner() => OnPage(async (window, page) =>
    {
        _server.SweepWorktreesError = new Error("SND-AUTH-002", ErrorKind.Forbidden, "sweeping worktrees is for the person");

        Click(Named<Button>(window, "WorktreesSweep"));
        await Until(window, () => page.HasError);

        Assert.True(Visible(window, "WorktreesError"));
        Assert.Contains("SND-AUTH-002", Named<TextBlock>(window, "WorktreesErrorText").Text, StringComparison.Ordinal);
        Assert.False(Visible(window, "WorktreesSweepAsk"));
    });

    [Fact]
    public Task Remove_puts_focus_on_its_confirm_button() => OnPage(async (window, _) =>
    {
        var second = Frames(window)[1];

        Click(In<Button>(second, "WorktreeRemove"));

        await Until(window, () => ReferenceEquals(window.FocusManager?.GetFocusedElement(), In<Button>(second, "WorktreeRemoveConfirm")));
    });

    [Fact]
    public Task The_cap_banner_shows_only_when_a_cap_is_served() => OnPage(async (window, page) =>
    {
        Assert.False(Visible(window, "WorktreesCap"));
        _server.WorktreeCap = 3;

        await page.Refresh(_url, Token);
        Settle(window);

        Assert.True(Visible(window, "WorktreesCap"));
        Assert.Equal("Active worktrees: aw 3/3. A full repo can't take a new one: remove or sweep first.", Named<TextBlock>(window, "WorktreesCapText").Text);
    });
}
