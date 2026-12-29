using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Workshop;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>"Try it" in the real shell window (issue 7050): each state shows its own buttons, the keyboard does the task, and a frame of each is kept.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class TryItViewTests : FrameHost
{
    private const string Tree = "/work/wt";

    private static readonly string[] _buttons = ["TryApproveButton", "TryCancelButton", "TryStartAgainButton", "TryStopAgainButton", "TryLookAgainButton", "TryRetryButton", "TryStopButton"];

    private static WorkshopStepView WebStep { get; } = new("web", "server", ["npm", "run", "dev", "--", "--port", "{port}"], Dir: "web", Ready: "/", Settings: ".env", Open: true);

    private static WorkshopRunView Run(string state, string? url = null, string? detail = null, params string[] lines) =>
        new("r1", "demo", Tree, state, detail, url, A.Noon, EndedAt: null,
            [new WorkshopRunStepView("install", "command", "done", Port: null, ExitCode: 0, []), new WorkshopRunStepView("web", "server", string.Equals(state, "starting", StringComparison.Ordinal) ? "running" : "failed", 5173, ExitCode: null, lines)]);

    private Task OnTry(Action setUp, Func<ShellWindow, TryItViewModel, Task> body, double? width = null) => OnUi(async () =>
    {
        base.Web = new FakeWebEngine();
        Server.SeedWorktrees(new WorktreeView("wt_1", Tree, "demo", "b", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        setUp();
        var (window, shell) = await Connected(width: width);
        shell.GoTo(PageId.Workshop);
        var trying = shell.Workshop.TryIt ?? throw new InvalidOperationException("no Try it");
        _ = trying.Open(new TryTarget("c1", "Fix the list of boards", ["wt_1"]));
        Settle(window);
        await body(window, trying);
        trying.Leave();
    });

    private static void Both(ShellWindow window, string name)
    {
        Frame(window, name, "try-");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Frame(window, name + "-light", "try-");
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle(window);
    }

    private static string[] Shown(ShellWindow window) => [.. _buttons.Where(b => Visible(window, b))];

    private void Unapproved(IReadOnlyList<WorkshopStepView>? previous = null) =>
        Server.Workshop = new WorkshopView("demo", Tree, "h1", Approved: false, Approval: null, Commit: null, Doubt: null, [WebStep], [new WorkshopSettingsFileView(".env", Found: true, ["API_URL"])], previous);

    [Fact]
    public Task The_steps_show_with_approve_focused_and_Enter_approves() => OnTry(() => Unapproved(), (window, _) =>
    {
        Assert.Equal(["TryApproveButton"], Shown(window));
        Assert.True(Named<Button>(window, "TryApproveButton").IsFocused);
        Both(window, "ask");

        Server.WorkshopApproval = new WorkshopApprovalView("demo", "/work", "h1", A.Noon, "human", Worktree: null, Commit: null);
        Server.WorkshopRun = Run("starting", url: null, detail: null, "compiling the app");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        Settle(window);

        Assert.Equal(["TryCancelButton"], Shown(window));
        Both(window, "starting");
        return Task.CompletedTask;
    });

    [Fact]
    public Task Changed_steps_show_what_changed() => OnTry(() => Unapproved([WebStep with { Run = ["npm", "start"] }]), (window, _) =>
    {
        Both(window, "changed");
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_narrow_window_keeps_the_button() => OnTry(() => Unapproved(), (window, _) =>
    {
        Both(window, "narrow");
        Assert.True(Visible(window, "TryApproveButton"));
        return Task.CompletedTask;
    }, width: 1000);

    [Fact]
    public Task A_running_app_shows_its_page_with_stop_and_back() => OnTry(() => Server.WorkshopRuns = [Run("ready", "http://127.0.0.1:5173/")], (window, _) =>
    {
        Assert.Equal(["TryStopButton"], Shown(window));
        Assert.True(Visible(window, "TryBackButton"));
        Assert.True(Visible(window, "WorkshopSurface"));
        Both(window, "running");
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_crash_offers_to_start_again() => OnTry(() => Server.WorkshopRuns = [Run("starting")], async (window, trying) =>
    {
        Server.WorkshopRun = Run("stopped-by-a-crash", url: null, "web ended with 1", "panic: the port is gone");
        Clock.Advance(TimeSpan.FromMilliseconds(500));
        await Until(window, () => trying.Stage == TryStage.Crashed);

        Assert.Equal(["TryStartAgainButton"], Shown(window));
        Both(window, "crashed");
    });

    [Fact]
    public Task A_repo_without_the_file_has_one_button() => OnTry(() => Server.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file"), (window, _) =>
    {
        Assert.Equal(["TryLookAgainButton"], Shown(window));
        Both(window, "no-file");
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_refusal_says_why_and_offers_to_try_again() => OnTry(() => Server.Workshop = new Error("SND-WORKSHOP-002", ErrorKind.Invalid, "step 'web' has no ready path"), (window, _) =>
    {
        Assert.Equal(["TryRetryButton"], Shown(window));
        Both(window, "error");
        return Task.CompletedTask;
    });

    [Fact]
    public Task Escape_goes_back_to_the_board() => OnTry(() => Unapproved(), (window, trying) =>
    {
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.Equal(TryStage.None, trying.Stage);
        Assert.False(Visible(window, "WorkshopTryBar"));
        return Task.CompletedTask;
    });
}
