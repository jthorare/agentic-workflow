using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Workshop;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Headless shell tests for "Try it" from a board card and Esc layering (issue 7050, rows 116 and 120).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class TryItViewTests : FrameHost
{
    private const string Tree = "/work/wt";
    private const string PageUrl = "http://127.0.0.1:5173/";

    private FakeWebPage Page => (Web ?? throw new InvalidOperationException("no engine")).Last;

    private Task OnBoardWithWorktree(Func<ShellWindow, ShellViewModel, Task> body) => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        Server.SeedWorktrees(new WorktreeView("wt_1", Tree, "demo-app", "feat/demo", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        var withWt = BoardSamples.Card("crd_wt", "In Progress", "Add search filter") with { Worktrees = ["wt_1"] };
        var withoutWt = BoardSamples.Card("crd_plain", "To Do", "Write docs");
        var board = BoardSamples.Board([withWt, withoutWt], [], leftBehind: 0, BoardSamples.Github);
        Server.SeedBoards(board with { Board = board.Board with { Repo = "demo-app" } });
        Server.Workshop = new WorkshopView("demo-app", Tree, "h1", Approved: false, Approval: null, Commit: null, Doubt: null,
            [new WorkshopStepView("web", "server", ["npm", "run", "dev"], Dir: null, Ready: "/", Settings: null, Open: true)], [], Previous: null);

        var (window, shell) = await Connected();
        Assert.True(shell.OpenBoard());
        await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), CancellationToken.None);
        Settle(window);
        await body(window, shell);
    });

    [Fact]
    public Task Try_it_shows_only_for_cards_with_a_worktree_and_opens_Workshop_then_Esc_returns_to_board() => OnBoardWithWorktree((window, shell) =>
    {
        var cards = shell.Board.Columns.SelectMany(static c => c.Cards).ToList();
        shell.Board.SelectCard(cards.Single(static c => string.Equals(c.Id, "crd_plain", StringComparison.Ordinal)));
        Settle(window);
        Assert.False(Visible(window, "DetailTryItButton"));

        shell.Board.SelectCard(cards.Single(static c => string.Equals(c.Id, "crd_wt", StringComparison.Ordinal)));
        Settle(window);
        Assert.True(Visible(window, "DetailTryItButton"));

        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal((PageId.Workshop, TryStage.Ask), (shell.CurrentPage, shell.Workshop.TryIt!.Stage));
        Assert.True(Visible(window, "WorkshopTryBar"));
        Assert.True(Visible(window, "WorkshopTry"));

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.Equal((PageId.Work, TryStage.None), (shell.CurrentPage, shell.Workshop.TryIt.Stage));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Try_it_shows_for_a_started_card_with_a_session_worktree_and_opens_Workshop() => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        Server.FreshWorktrees =
        [
            new WorktreeView(WorktreeId: null, Tree, "demo-app", "sindri/open/launch/work", string.Empty, Reclaimable: false, Tracked: false, Dirty: false, Merged: false, Missing: false, string.Empty, Session: "claude-code/s1"),
        ];
        var withSession = BoardSamples.Card("crd_sess", "In Progress", "Started card") with { Sessions = ["claude-code/s1"] };
        var board = BoardSamples.Board([withSession], [], leftBehind: 0, BoardSamples.Github);
        Server.SeedBoards(board with { Board = board.Board with { Repo = "owner/demo-app" } });
        Server.Workshop = new WorkshopView("demo-app", Tree, "h1", Approved: false, Approval: null, Commit: null, Doubt: null,
            [new WorkshopStepView("web", "server", ["npm", "run", "dev"], Dir: null, Ready: "/", Settings: null, Open: true)], [], Previous: null);

        var (window, shell) = await Connected();
        Assert.True(shell.OpenBoard());
        await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), CancellationToken.None);
        Settle(window);

        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_sess", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Assert.True(Visible(window, "DetailTryItButton"));

        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal((PageId.Workshop, TryStage.Ask), (shell.CurrentPage, shell.Workshop.TryIt!.Stage));
        Assert.Contains("read demo-app", Server.WorktreeCallLog, StringComparer.Ordinal);
    });

    [Fact]
    public Task Esc_closes_modal_overlay_before_leaving_Try_it() => OnBoardWithWorktree((window, shell) =>
    {
        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_wt", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(TryStage.Ask, shell.Workshop.TryIt!.Stage);

        shell.Palette.Open();
        Settle(window);
        Assert.True(shell.Palette.IsOpen);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.False(shell.Palette.IsOpen);
        Assert.Equal((PageId.Workshop, TryStage.Ask), (shell.CurrentPage, shell.Workshop.TryIt.Stage));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Esc_stops_fault_marking_before_leaving_live_Try_it() => OnBoardWithWorktree((window, shell) =>
    {
        Server.WorkshopRuns = [new WorkshopRunView("r1", "demo-app", Tree, "ready", Detail: null, PageUrl, A.Noon, EndedAt: null, [])];
        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_wt", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Page.Load(PageUrl);
        Settle(window);
        Assert.Equal(TryStage.Live, shell.Workshop.TryIt!.Stage);

        Named<Button>(window, "WorkshopMark").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.True(shell.Workshop.Marking!.IsMarking);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.False(shell.Workshop.Marking.IsMarking);
        Assert.Equal((PageId.Workshop, TryStage.Live), (shell.CurrentPage, shell.Workshop.TryIt.Stage));

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.Equal((PageId.Work, TryStage.None), (shell.CurrentPage, shell.Workshop.TryIt.Stage));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Try_it_with_active_front_door_bootstraps_proxy_and_keeps_token_out_of_address_bar() => OnBoardWithWorktree((window, shell) =>
    {
        const string frontDoor = "http://localhost:4101";
        const string bootstrap = "http://localhost:4101/_sindri/bootstrap?token=secret123";
        Server.WorkshopRuns = [new WorkshopRunView("r1", "demo-app", Tree, "ready", Detail: null, PageUrl, A.Noon, EndedAt: null, []) { FrontDoorUrl = frontDoor }];
        Server.WorkshopBootstrap = new WorkshopBootstrapView("r1", frontDoor, bootstrap);

        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_wt", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal(TryStage.Live, shell.Workshop.TryIt!.Stage);
        Assert.Equal(["go " + bootstrap], Page.Calls);
        var address = Named<TextBox>(window, "WorkshopAddress").Text ?? string.Empty;
        Assert.Equal("localhost:4101", address);
        Assert.DoesNotContain("secret123", address, StringComparison.Ordinal);

        Page.Load("http://localhost:4101/");
        Settle(window);
        Assert.Equal("http://localhost:4101/", shell.Workshop.CurrentAddress);
        return Task.CompletedTask;
    });

    private static void Both(ShellWindow window, string name)
    {
        Frame(window, name, "try-");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Frame(window, name + "-light", "try-");
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle(window);
    }

    [Fact]
    public Task A_repo_without_the_file_previews_a_draft_and_saves_it_from_the_keyboard() => OnBoardWithWorktree((window, shell) =>
    {
        var approval = Server.Workshop;
        Server.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");
        Server.WorkshopDraft = new WorkshopDraftView("demo-app", Tree, "d1", Exists: false, ["package.json"], ["Check that 'web' reads PORT."],
            [new WorkshopStepView("web", "server", ["npm", "run", "dev"], Dir: null, Ready: "/", Settings: null, Open: true)]);
        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_wt", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.True(Visible(window, "TryDraftButton"));
        Both(window, "learn-no-file");

        Named<Button>(window, "TryDraftButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(TryStage.Draft, shell.Workshop.TryIt!.Stage);
        Assert.True(Named<Button>(window, "TrySaveDraftButton").IsFocused);
        Both(window, "learn-draft");

        Server.Workshop = approval;
        Server.WrittenWorkshopDraft = new WrittenWorkshopDraftView("demo-app", Tree + "/.agentic-workflow/workshop.json", "d1");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        Settle(window);
        Assert.Equal(TryStage.Ask, shell.Workshop.TryIt.Stage);
        Both(window, "learn-saved");
        return Task.CompletedTask;
    });
}
