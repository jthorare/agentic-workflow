using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Workshop;
using Aw.Sindri.Contracts.Worktrees;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Aw.Sindri.Ui.Views.Shell;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>The Workshop in the real shell window with a fake engine: the keyboard does the whole task, keys typed into the web page stay there, and the page is out of the window before it closes.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkshopPageViewTests : FrameHost
{
    private const string Home = "http://localhost:5173/";

    private static readonly string[] _draftControls =
    [
        "FaultStopButton",
        "FaultSentence",
        "FaultDetails",
        "FaultLarge",
        "FaultPictureButton",
        "FaultBoards",
        "FaultTargets",
        "FaultSend",
        "FaultAddOnly",
    ];

    private static readonly string[] _scrollableFaultFields =
    [
        "FaultStopButton",
        "FaultPart",
        "FaultSentence",
        "FaultDetails",
        "FaultUndo",
        "FaultLarge",
        "FaultPicture",
        "FaultPictureLine",
        "FaultPictureButton",
        "FaultBoards",
        "FaultTargets",
    ];

    private static readonly string[] _footerButtons =
    [
        "FaultSend",
        "FaultAddOnly",
    ];

    private Task OnWorkshop(Func<ShellWindow, ShellViewModel, Task> body, double? height = null) => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        var (window, shell) = await Connected(height: height);
        shell.GoTo(PageId.Workshop);
        Settle(window);
        await body(window, shell);
    });

    private FakeWebPage Page => (Web ?? throw new InvalidOperationException("no engine")).Last;

    private void OpenByKeyboard(ShellWindow window)
    {
        window.KeyTextInput("localhost:5173");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        Page.Load(Home);
        Settle(window);
    }

    [Fact]
    public Task Two_sign_ins_show_the_app_side_by_side_at_one_width() => OnWorkshop((window, _) =>
    {
        OpenByKeyboard(window);
        var first = Named<WebSurface>(window, "WorkshopSurface");
        var wide = first.Bounds.Width;

        Named<Button>(window, "WorkshopTwo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var second = Named<WebSurface>(window, "WorkshopSecondSurface");
        Assert.NotNull(TopLevel.GetTopLevel(Page.Surface));
        Assert.True(Visible(window, "WorkshopSignInA"));
        Assert.Equal(first.Bounds.Width, second.Bounds.Width, precision: 0);
        Assert.True(first.Bounds.Width < (wide / 2) + 1);
        Frame(window, "two", "workshop-");

        Named<Button>(window, "WorkshopTwo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.False(Visible(window, "WorkshopSecond"));
        Assert.Equal(wide, first.Bounds.Width, precision: 1);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_address_has_the_focus_and_Enter_opens_it() => OnWorkshop((window, _) =>
    {
        Assert.True(Named<TextBox>(window, "WorkshopAddress").IsFocused);

        OpenByKeyboard(window);

        Assert.Equal(["go " + Home], Page.Calls);
        Assert.NotNull(TopLevel.GetTopLevel(Page.Surface));
        Assert.False(Visible(window, "WorkshopEmpty"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Keys_typed_into_the_web_page_never_move_Sindri() => OnWorkshop((window, shell) =>
    {
        OpenByKeyboard(window);
        Assert.True(Page.Surface.Focus());
        Page.TakesKeys = false;

        window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.G, "g");
        window.KeyPress(Key.H, RawInputModifiers.None, PhysicalKey.H, "h");
        window.KeyPress(Key.N, RawInputModifiers.None, PhysicalKey.N, "n");
        window.KeyPress(Key.OemQuestion, RawInputModifiers.Shift, PhysicalKey.Slash, "?");
        Settle(window);

        Assert.Equal((PageId.Workshop, false, false), (shell.CurrentPage, shell.QuickAdd.IsOpen, shell.Shortcuts.IsOpen));
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_palette_opens_from_inside_the_web_page() => OnWorkshop((window, shell) =>
    {
        OpenByKeyboard(window);
        Assert.True(Page.Surface.Focus());

        window.KeyPress(Key.K, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control, PhysicalKey.K, "k");
        Settle(window);

        Assert.True(shell.Palette.IsOpen);
        return Task.CompletedTask;
    });

    [Fact]
    public Task F6_leaves_the_web_page() => OnWorkshop((window, _) =>
    {
        OpenByKeyboard(window);
        Assert.True(Page.Surface.Focus());

        window.KeyPress(Key.F6, RawInputModifiers.None, PhysicalKey.F6, keySymbol: null);
        Settle(window);

        Assert.False(Page.Surface.IsFocused);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_page_that_is_left_is_out_of_the_window_before_it_is_closed() => OnWorkshop((window, shell) =>
    {
        OpenByKeyboard(window);

        shell.GoTo(PageId.Home);

        Assert.Equal((true, false), (Page.IsClosed, Page.ClosedInWindow));
        Settle(window);
        return Task.CompletedTask;
    });

    [Fact]
    public Task An_app_that_does_not_answer_shows_one_way_on() => OnWorkshop((window, _) =>
    {
        OpenByKeyboard(window);
        Page.Say(WebPageStep.Failed, Home, reason: "Connection refused");
        Settle(window);

        Assert.True(Visible(window, "WorkshopFailed"));
        Named<Button>(window, "WorkshopTryAgain").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(2, Page.Calls.Count);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_link_on_System_opens_the_Workshop() => OnWorkshop((window, shell) =>
    {
        shell.GoTo(PageId.System);
        Settle(window);

        Frame(window, "system", "workshop-");
        var link = Named<Button>(window, "WorkshopLink");
        AssertInsideWindow(window, WindowBounds(window, link), "WorkshopLink");
        Assert.True(WindowBounds(window, link).Bottom <= WindowBounds(window, Named<Control>(window, "HealthPage")).Top);
        link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        Assert.Equal(PageId.Workshop, shell.CurrentPage);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Mark_a_fault_a_click_on_the_page_and_a_sentence_make_a_card() => OnWorkshop((window, shell) =>
    {
        Server.SeedBoards(BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github));
        Assert.False(Visible(window, "WorkshopMark"));
        OpenByKeyboard(window);
        (Page.Answer, Page.Shows) = (PartAnswers.PayButton, PagePictures.Of(ground: 255, others: 900, other: 20));
        Named<Button>(window, "WorkshopMark").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var layer = Named<MarkLayer>(window, "WorkshopMarkLayer");
        Assert.True(layer.IsFocused);
        Assert.Equal(Page.Surface.Bounds.Size, layer.Bounds.Size);

        var at = layer.TranslatePoint(new Point(50, 50), window) ?? default;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
        window.KeyTextInput("Does nothing");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        Settle(window);

        Assert.Equal("Does nothing", Assert.Single(Server.AddedCards).Title);
        _ = Assert.Single(Server.KeptPictures);
        Assert.True(Visible(window, "FaultOpenCard"));
        Assert.True(shell.Workshop.CanMark);
        Named<Button>(window, "FaultDismiss").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.False(Visible(window, "WorkshopFault"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_draft_columns_vertical_scrollbar_never_covers_its_fields() => OnWorkshop(async (window, shell) =>
    {
        Server.SeedBoards(
            BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github),
            new ComposedBoardView(new BoardRowView("brd_2", "Design", ["Backlog", "Done"], "acme/app"), [], [], 0, BoardSamples.Github));
        OpenByKeyboard(window);
        (Page.Answer, Page.Shows) = (PartAnswers.PayButton, PagePictures.Of(ground: 255, others: 900, other: 20));
        Named<Button>(window, "WorkshopMark").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var layer = Named<MarkLayer>(window, "WorkshopMarkLayer");
        var at = layer.TranslatePoint(new Point(50, 50), window) ?? default;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);

        var drawer = Named<Control>(window, "WorkshopFault");
        var scroll = Named<ScrollViewer>(drawer, "WorkshopFaultScroll");
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height, string.Create(CultureInfo.InvariantCulture, $"expected vertical overflow: extent={scroll.Extent.Height:0.##}, viewport={scroll.Viewport.Height:0.##}"));
        var (barLeft, barWidth) = ProbeVerticalScrollBar(window, scroll);
        Assert.True(scroll.Padding.Right > barWidth, string.Create(CultureInfo.InvariantCulture, $"WorkshopFaultScroll right padding {scroll.Padding.Right:0.##} should exceed vertical scrollbar width {barWidth:0.##}"));
        var form = drawer.GetVisualDescendants().OfType<FaultForm>().Single();
        AssertClearOfScrollBar(scroll, Assert.IsType<Control>(scroll.Content, exactMatch: false), barLeft, barWidth);
        foreach (var name in _draftControls)
        {
            AssertClearOfScrollBar(scroll, Named<Control>(form, name), barLeft, barWidth);
        }

        Assert.DoesNotContain(scroll, Named<Control>(form, "FaultSend").GetVisualAncestors().OfType<ScrollViewer>());
        Assert.DoesNotContain(scroll, Named<Control>(form, "FaultAddOnly").GetVisualAncestors().OfType<ScrollViewer>());
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultSend");
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultAddOnly");

        Named<TextBox>(form, "FaultSentence").Text = "Button stays disabled";
        Settle(window);
        await AssertSendFailurePinned(window, shell, drawer, scroll, form);
        AssertClearOfScrollBar(scroll, Named<Control>(form, "FaultProblem"), barLeft, barWidth);
    }, height: 600);

    private static void AssertClearOfScrollBar(ScrollViewer scroll, Control control, double barLeft, double barWidth)
    {
        Assert.True(control.IsEffectivelyVisible, $"{control.Name ?? control.GetType().Name} should be visible");
        var rightEdge = control.TranslatePoint(new Point(control.Bounds.Width, 0), scroll);
        Assert.True(rightEdge.HasValue, $"{control.Name ?? control.GetType().Name} could not be mapped to WorkshopFault");
        var right = rightEdge.Value.X;
        Assert.True(right < barLeft, string.Create(CultureInfo.InvariantCulture, $"{control.Name ?? control.GetType().Name} right edge {right:0.##} overlaps vertical scrollbar at {barLeft:0.##} (barWidth={barWidth:0.##}, paddingRight={scroll.Padding.Right:0.##})"));
    }

    [Fact]
    public Task Fault_send_buttons_stay_visible_without_scrolling_at_920px_window_height() => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        SeedTwoBoardsWithLiveTryRun();
        var (window, shell) = await Connected(width: 1440, height: 920);
        await OpenTryItAndMarkFault(window, shell);

        var drawer = Named<Control>(window, "WorkshopFault");
        Assert.True(drawer.IsEffectivelyVisible);
        var scrollers = drawer.GetSelfAndVisualDescendants()
            .OfType<ScrollViewer>()
            .Where(static s => !s.GetVisualAncestors().OfType<TextBox>().Any())
            .ToList();
        Assert.All(scrollers, static s => Assert.Equal(0, s.Offset.Y));

        AssertActionVisibleWithoutScrolling(window, drawer, "FaultSend");
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultAddOnly");
    });

    private void SeedTwoBoardsWithLiveTryRun()
    {
        const string tree = "/work/wt-1";
        Server.SeedWorktrees(new WorktreeView("wt_1", tree, "app", "feat/app", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        var card = BoardSamples.Card("crd_1", "In Progress", "Checkout") with { Worktrees = ["wt_1"] };
        Server.SeedBoards(
            BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github),
            new ComposedBoardView(new BoardRowView("brd_2", "Design", ["Backlog", "Done"], "acme/app"), [], [], 0, BoardSamples.Github));
        Server.WorkshopRuns = [new WorkshopRunView("r1", "app", tree, "ready", Detail: null, Home, A.Noon, EndedAt: null, [])];
    }

    private async Task OpenTryItAndMarkFault(ShellWindow window, ShellViewModel shell)
    {
        Assert.True(shell.OpenBoard());
        await shell.Board.Refresh(Assert.IsType<Uri>(shell.Health.ApiUrl()), Token);
        Settle(window);

        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_1", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.Workshop.TryIt is { Stage: TryStage.Live } && Web is { Pages.Count: > 0 });
        Page.Load(Home);
        Settle(window);
        Assert.True(Visible(window, "WorkshopTryBar"));

        (Page.Answer, Page.Shows) = (PartAnswers.PayButton, PagePictures.Of(ground: 255, others: 900, other: 20));
        Named<Button>(window, "WorkshopMark").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var layer = Named<MarkLayer>(window, "WorkshopMarkLayer");
        var at = layer.TranslatePoint(new Point(50, 50), window) ?? default;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        await Until(window, () => shell.Workshop.Marking is { HasPart: true, ShowsBoards: true });
        var picture = Named<Image>(window, "FaultPicture");
        if (picture.Source is { Size.Height: <= 1 })
        {
            // Headless drawing decodes PNG streams as 1x1; supply a real 1280x800 snapshot source so FaultPicture lays out at its desktop height.
            picture.Source = new DrawingImage(new GeometryDrawing { Brush = Brushes.Gray, Geometry = new RectangleGeometry(new Rect(0, 0, 1280, 800)) });
        }

        Settle(window);
    }

    private static void AssertActionVisibleWithoutScrolling(ShellWindow window, Control drawer, string name)
    {
        var button = Named<Control>(drawer, name);
        Assert.True(button.IsEffectivelyVisible, $"{name} should be visible");
        Assert.True(button.Bounds.Height > 0, $"{name} should have non-zero height");

        var topInDrawer = button.TranslatePoint(default, drawer);
        var bottomInDrawer = button.TranslatePoint(new Point(0, button.Bounds.Height), drawer);
        Assert.True(topInDrawer.HasValue && bottomInDrawer.HasValue, $"{name} could not be mapped to WorkshopFault");
        Assert.True(topInDrawer.Value.Y >= 0, string.Create(CultureInfo.InvariantCulture, $"{name} top {topInDrawer.Value.Y:0.##} is above WorkshopFault"));
        Assert.True(bottomInDrawer.Value.Y <= drawer.Bounds.Height, string.Create(CultureInfo.InvariantCulture, $"{name} bottom {bottomInDrawer.Value.Y:0.##} exceeds WorkshopFault height {drawer.Bounds.Height:0.##}"));

        var bottomInWindow = button.TranslatePoint(new Point(0, button.Bounds.Height), window);
        Assert.True(bottomInWindow.HasValue, $"{name} could not be mapped to ShellWindow");
        Assert.True(bottomInWindow.Value.Y <= window.Bounds.Height, string.Create(CultureInfo.InvariantCulture, $"{name} bottom {bottomInWindow.Value.Y:0.##} exceeds window height {window.Bounds.Height:0.##}"));
        AssertNotClippedByAncestorScrollers(button, name);
    }

    private static void AssertNotClippedByAncestorScrollers(Control button, string name)
    {
        foreach (var scroller in button.GetVisualAncestors().OfType<ScrollViewer>())
        {
            Assert.Equal(0, scroller.Offset.Y);
            var top = button.TranslatePoint(default, scroller);
            var bottom = button.TranslatePoint(new Point(0, button.Bounds.Height), scroller);
            Assert.True(top.HasValue && bottom.HasValue, $"{name} could not be mapped to ancestor ScrollViewer");
            Assert.True(top.Value.Y >= 0 && bottom.Value.Y <= scroller.Viewport.Height,
                string.Create(CultureInfo.InvariantCulture, $"{name} [{top.Value.Y:0.##}..{bottom.Value.Y:0.##}] is clipped by {scroller.Name ?? nameof(ScrollViewer)} viewport height {scroller.Viewport.Height:0.##}"));
        }
    }

    [Fact]
    public Task Try_it_setup_card_prefers_originating_board_when_multiple_boards_share_a_repo() => OnUi(async () =>
    {
        const string tree = "/work/wt";
        Web = new FakeWebEngine();
        Server.SeedWorktrees(new WorktreeView("wt_2", tree, "demo-app", "feat/demo", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        var card1 = BoardSamples.Card("crd_1", "To Do", "Main task");
        var card2 = BoardSamples.Card("crd_2", "In Progress", "Design task") with { Worktrees = ["wt_2"] };
        var board1 = BoardSamples.Board([card1], [], leftBehind: 0, BoardSamples.Github);
        Server.SeedBoards(
            board1 with { Board = board1.Board with { Repo = "demo-app" } },
            new ComposedBoardView(new BoardRowView("brd_2", "Design", ["Backlog", "In Progress", "Done"], "demo-app"), [card2], [], 0, BoardSamples.Github));
        Server.Workshop = new Error("SND-WORKSHOP-001", ErrorKind.NotFound, "no file");

        var (window, shell) = await Connected();
        Assert.True(shell.OpenBoard());
        await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
        await shell.Board.Pick("brd_2", Token);
        Settle(window);

        var card = shell.Board.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_2", StringComparison.Ordinal));
        shell.Board.SelectCard(card);
        Settle(window);
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.Workshop.TryIt is { Stage: TryStage.NoFile });

        await Assert.IsType<TryItViewModel>(shell.Workshop.TryIt).AskAgent();

        Assert.Equal("brd_2", Assert.Single(Server.AddedCards).Board);
    });

    [Fact]
    public Task Fault_form_fields_stay_reachable_and_unclipped_at_920px_window_height() => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        SeedTwoBoardsWithLiveTryRun();
        var (window, shell) = await Connected(width: 1440, height: 920);
        await OpenTryItAndMarkFault(window, shell);

        var drawer = Named<Control>(window, "WorkshopFault");
        var scroll = Named<ScrollViewer>(drawer, "WorkshopFaultScroll");
        var footer = Named<Control>(drawer, "FaultFooter");
        var content = Assert.IsType<Control>(scroll.Content, exactMatch: false);

        FillOverflowingFaultFields(window, drawer);

        Assert.True(scroll.Viewport.Height > 0);
        Assert.Equal(0, scroll.Offset.Y);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height,
            string.Create(CultureInfo.InvariantCulture, $"expected vertical overflow at 1440x920: extent={scroll.Extent.Height:0.##}, viewport={scroll.Viewport.Height:0.##}"));

        var footerTop = AssertScrollAboveFooter(drawer, scroll, footer);
        var scrollBar = ProbeVerticalScrollBar(window, scroll);
        Assert.False(Visible(drawer, "FaultDismiss"));

        var visibleFields = VisibleScrollableFaultFields(content);
        AssertEveryFieldReachableByScrolling(window, drawer, scroll, footer, content, footerTop, scrollBar, visibleFields);
    });

    private static void FillOverflowingFaultFields(ShellWindow window, Control drawer)
    {
        Named<TextBox>(drawer, "FaultSentence").Text = string.Join(
            Environment.NewLine,
            Enumerable.Range(1, 6).Select(static i => string.Create(CultureInfo.InvariantCulture, $"Checkout line {i}: Pay button stays unresponsive after click.")));
        Named<TextBox>(drawer, "FaultDetails").Text = string.Join(
            Environment.NewLine,
            Enumerable.Range(1, 10).Select(static i => string.Create(CultureInfo.InvariantCulture, $"Detail line {i}: element <button id=\"pay\"> stayed disabled in checkout.")));
        Settle(window);
    }

    private static List<Control> VisibleScrollableFaultFields(Control content)
    {
        var visibleFields = content.GetVisualDescendants()
            .OfType<Control>()
            .Where(static c => c.TemplatedParent is null
                && c.Name is not null
                && !string.Equals(c.Name, "FaultFields", StringComparison.Ordinal)
                && c.IsEffectivelyVisible)
            .ToList();
        Assert.Equal(_scrollableFaultFields, visibleFields.Select(static c => c.Name ?? string.Empty).ToArray());
        return visibleFields;
    }

    private static void AssertEveryFieldReachableByScrolling(
        ShellWindow window,
        Control drawer,
        ScrollViewer scroll,
        Control footer,
        Control content,
        double footerTop,
        (double Left, double Width) scrollBar,
        List<Control> visibleFields)
    {
        var maxOffset = scroll.Extent.Height - scroll.Viewport.Height;
        Assert.True(maxOffset > 0);

        foreach (var field in visibleFields)
        {
            AssertFieldLayoutAndExtent(scroll, content, field, scrollBar);
            var topInContent = field.TranslatePoint(default, content);
            Assert.True(topInContent.HasValue, $"{field.Name} could not be mapped to scroll content");

            scroll.Offset = new Vector(0, Math.Clamp(topInContent.Value.Y, 0, maxOffset));
            Settle(window);

            AssertFieldReachableInViewport(drawer, scroll, footerTop, scrollBar, field);
            AssertFooterPinned(window, drawer, footer);
        }

        Assert.True(scroll.Offset.Y > 0, "expected scrolling to advance beyond top offset for lower fields");
    }

    private static double AssertScrollAboveFooter(Control drawer, ScrollViewer scroll, Control footer)
    {
        Assert.True(footer.IsEffectivelyVisible);
        var scrollBottom = scroll.TranslatePoint(new Point(0, scroll.Bounds.Height), drawer);
        var footerTop = footer.TranslatePoint(default, drawer);
        var footerBottom = footer.TranslatePoint(new Point(0, footer.Bounds.Height), drawer);
        Assert.True(scrollBottom.HasValue && footerTop.HasValue && footerBottom.HasValue);
        Assert.True(scrollBottom.Value.Y <= footerTop.Value.Y,
            string.Create(CultureInfo.InvariantCulture, $"WorkshopFaultScroll bottom {scrollBottom.Value.Y:0.##} overlaps FaultFooter top {footerTop.Value.Y:0.##}"));
        Assert.True(footerBottom.Value.Y <= drawer.Bounds.Height,
            string.Create(CultureInfo.InvariantCulture, $"FaultFooter bottom {footerBottom.Value.Y:0.##} exceeds WorkshopFault height {drawer.Bounds.Height:0.##}"));
        return footerTop.Value.Y;
    }

    private static (double Left, double Width) ProbeVerticalScrollBar(ShellWindow window, ScrollViewer scroll)
    {
        var bar = scroll.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Vertical && ReferenceEquals(b.TemplatedParent, scroll));
        var center = bar.TranslatePoint(new Point(bar.Bounds.Width / 2, bar.Bounds.Height / 2), window);
        Assert.True(center.HasValue);
        window.MouseMove(center.Value);
        Settle(window);
        var origin = bar.TranslatePoint(default, scroll);
        Assert.True(origin.HasValue && bar.IsEffectivelyVisible && bar.Bounds.Width > 0);
        return (origin.Value.X, bar.Bounds.Width);
    }

    private static void AssertFieldLayoutAndExtent(ScrollViewer scroll, Control content, Control field, (double Left, double Width) scrollBar)
    {
        var label = field.Name ?? field.GetType().Name;
        Assert.True(field.IsEffectivelyVisible, $"{label} should be visible");
        Assert.True(field.Bounds.Width > 0 && field.Bounds.Height > 0,
            string.Create(CultureInfo.InvariantCulture, $"{label} should have non-zero size (got {field.Bounds.Width:0.##}x{field.Bounds.Height:0.##})"));

        var left = field.TranslatePoint(default, scroll);
        var right = field.TranslatePoint(new Point(field.Bounds.Width, 0), scroll);
        Assert.True(left.HasValue && right.HasValue, $"{label} could not be mapped to WorkshopFaultScroll");
        Assert.True(left.Value.X >= 0 && right.Value.X <= scroll.Viewport.Width,
            string.Create(CultureInfo.InvariantCulture, $"{label} horizontal span [{left.Value.X:0.##}..{right.Value.X:0.##}] clipped outside viewport width {scroll.Viewport.Width:0.##}"));
        AssertClearOfScrollBar(scroll, field, scrollBar.Left, scrollBar.Width);

        var topInContent = field.TranslatePoint(default, content);
        var bottomInContent = field.TranslatePoint(new Point(0, field.Bounds.Height), content);
        Assert.True(topInContent.HasValue && bottomInContent.HasValue, $"{label} could not be mapped to scroll content");
        Assert.True(topInContent.Value.Y >= 0 && bottomInContent.Value.Y <= scroll.Extent.Height,
            string.Create(CultureInfo.InvariantCulture, $"{label} vertical span [{topInContent.Value.Y:0.##}..{bottomInContent.Value.Y:0.##}] clipped outside scroll extent {scroll.Extent.Height:0.##}"));
        Assert.True(field.Bounds.Height <= scroll.Viewport.Height,
            string.Create(CultureInfo.InvariantCulture, $"{label} height {field.Bounds.Height:0.##} exceeds WorkshopFaultScroll viewport height {scroll.Viewport.Height:0.##}"));
    }

    private static void AssertFieldReachableInViewport(Control drawer, ScrollViewer scroll, double footerTop, (double Left, double Width) scrollBar, Control field)
    {
        var label = field.Name ?? field.GetType().Name;
        var topLeft = field.TranslatePoint(default, scroll);
        var bottomRight = field.TranslatePoint(new Point(field.Bounds.Width, field.Bounds.Height), scroll);
        var bottomInDrawer = field.TranslatePoint(new Point(0, field.Bounds.Height), drawer);
        Assert.True(topLeft.HasValue && bottomRight.HasValue && bottomInDrawer.HasValue, $"{label} could not be mapped");
        Assert.True(topLeft.Value.Y >= -0.5 && bottomRight.Value.Y <= scroll.Viewport.Height + 0.5,
            string.Create(CultureInfo.InvariantCulture, $"{label} [{topLeft.Value.Y:0.##}..{bottomRight.Value.Y:0.##}] is clipped outside WorkshopFaultScroll viewport {scroll.Viewport.Height:0.##} at offset {scroll.Offset.Y:0.##}"));
        Assert.True(bottomInDrawer.Value.Y <= footerTop + 0.5,
            string.Create(CultureInfo.InvariantCulture, $"{label} bottom {bottomInDrawer.Value.Y:0.##} is covered by FaultFooter at {footerTop:0.##} at offset {scroll.Offset.Y:0.##}"));
        Assert.True(topLeft.Value.X >= 0 && bottomRight.Value.X < scrollBar.Left,
            string.Create(CultureInfo.InvariantCulture, $"{label} horizontal span [{topLeft.Value.X:0.##}..{bottomRight.Value.X:0.##}] is clipped or overlaps vertical scrollbar at {scrollBar.Left:0.##}"));
    }

    private static void AssertFooterPinned(ShellWindow window, Control drawer, Control footer)
    {
        foreach (var name in _footerButtons)
        {
            var button = Named<Control>(footer, name);
            var top = button.TranslatePoint(default, footer);
            var bottom = button.TranslatePoint(new Point(0, button.Bounds.Height), footer);
            Assert.True(top.HasValue && bottom.HasValue, $"{name} could not be mapped to FaultFooter");
            Assert.True(top.Value.Y >= 0 && bottom.Value.Y <= footer.Bounds.Height,
                string.Create(CultureInfo.InvariantCulture, $"{name} [{top.Value.Y:0.##}..{bottom.Value.Y:0.##}] is clipped outside FaultFooter height {footer.Bounds.Height:0.##}"));
            AssertActionVisibleWithoutScrolling(window, drawer, name);
        }
    }

    [Fact]
    public Task Fault_problem_stays_visible_without_scrolling_on_send_failure_and_after_page_leaves() => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        SeedTwoBoardsWithLiveTryRun();
        var (window, shell) = await Connected(width: 1440, height: 920);
        await OpenTryItAndMarkFault(window, shell);

        var drawer = Named<Control>(window, "WorkshopFault");
        var scroll = Named<ScrollViewer>(drawer, "WorkshopFaultScroll");
        var form = drawer.GetVisualDescendants().OfType<FaultForm>().Single();
        FillOverflowingFaultFields(window, drawer);

        await AssertSendFailurePinned(window, shell, drawer, scroll, form);
        Assert.True(scroll.Extent.Height > scroll.Viewport.Height);

        Page.Say(WebPageStep.Started, Home + "next");
        Settle(window);

        Assert.False(shell.Workshop.Marking?.HasPart ?? true);
        Assert.False(Visible(drawer, "FaultFooter"));
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultProblem");
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultDismiss");
        var problem = Named<Control>(form, "FaultProblem");
        var problemBottom = problem.TranslatePoint(new Point(0, problem.Bounds.Height), drawer);
        var dismissTop = Named<Control>(form, "FaultDismiss").TranslatePoint(default, drawer);
        Assert.True(problemBottom.HasValue && dismissTop.HasValue);
        Assert.True(dismissTop.Value.Y >= problemBottom.Value.Y && dismissTop.Value.Y - problemBottom.Value.Y < 40,
            string.Create(CultureInfo.InvariantCulture, $"FaultDismiss top {dismissTop.Value.Y:0.##} should sit right under FaultProblem bottom {problemBottom.Value.Y:0.##}"));
    });

    private async Task AssertSendFailurePinned(ShellWindow window, ShellViewModel shell, Control drawer, ScrollViewer scroll, FaultForm form)
    {
        Server.BoardWriteError = new Error("SND-BOARD-001", ErrorKind.Unavailable, "server busy");
        Named<Button>(form, "FaultSend").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !string.IsNullOrEmpty(shell.Workshop.Marking?.Problem));
        Settle(window);

        Assert.Equal(0, scroll.Offset.Y);
        Assert.DoesNotContain(scroll, Named<Control>(form, "FaultProblem").GetVisualAncestors().OfType<ScrollViewer>());
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultProblem");
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultSend");
        AssertActionVisibleWithoutScrolling(window, drawer, "FaultAddOnly");
    }

    [Fact]
    public Task Xray_button_opens_beside_the_web_surface_without_overlapping_it() => OnWorkshop(async (window, shell) =>
    {
        SeedXrayRun();
        OpenByKeyboard(window);
        var surface = Named<WebSurface>(window, "WorkshopSurface");
        var initialWidth = surface.Bounds.Width;
        Assert.False(Visible(window, "WorkshopXrayOverlay"));

        Named<Button>(window, "WorkshopXray").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.Workshop.Xray is { IsOpen: true, HasEntries: true });
        Settle(window);

        var xray = Named<WorkshopXrayOverlay>(window, "WorkshopXrayOverlay");
        AssertXrayBesideWebSurface(window, surface, xray, initialWidth);
        AssertNoUnintendedWebSurfaceSiblingOverlay(surface);

        Frame(window, "xray", "workshop-");
        var endpoint = Named<TextBlock>(xray, "XrayEndpoint");
        Assert.Equal("OTLP http://127.0.0.1:54102", endpoint.Text);
        Assert.Equal(TextTrimming.None, endpoint.TextTrimming);
        Assert.True(WindowBounds(window, endpoint).Top >= WindowBounds(window, Named<Button>(xray, "XrayRefresh")).Bottom);
        var closeButton = Named<Button>(xray, "XrayClose");
        Assert.True(closeButton.Focus());
        closeButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.False(Visible(window, "WorkshopXrayOverlay"));
        Assert.Equal(initialWidth, surface.Bounds.Width, precision: 1);
        Assert.True(Named<Button>(window, "WorkshopXray").IsFocused);

        Named<Button>(window, "WorkshopXray").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.True(Named<Button>(xray, "XrayRefresh").Focus());
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Settle(window);

        Assert.False(Visible(window, "WorkshopXrayOverlay"));
        Assert.True(Named<Button>(window, "WorkshopXray").IsFocused);
    });

    [Fact]
    public Task Holding_Option_opens_Xray_beside_the_web_surface_and_coexists_with_Mark_a_fault() => OnWorkshop(async (window, shell) =>
    {
        SeedXrayRun();
        Server.SeedBoards(BoardSamples.Board([], [], leftBehind: 0, BoardSamples.Github));
        OpenByKeyboard(window);
        var surface = Named<WebSurface>(window, "WorkshopSurface");
        var xray = Named<WorkshopXrayOverlay>(window, "WorkshopXrayOverlay");
        var initialWidth = surface.Bounds.Width;

        window.KeyPress(Key.LeftAlt, RawInputModifiers.Alt, PhysicalKey.AltLeft, keySymbol: null);
        await Until(window, () => shell.Workshop.Xray is { IsHeld: true, HasEntries: true });
        Settle(window);
        AssertXrayBesideWebSurface(window, surface, xray, initialWidth);

        window.KeyRelease(Key.LeftAlt, RawInputModifiers.None, PhysicalKey.AltLeft, keySymbol: null);
        Settle(window);
        Assert.False(Visible(window, "WorkshopXrayOverlay"));
        Assert.Equal(initialWidth, surface.Bounds.Width, precision: 1);

        Named<Button>(window, "WorkshopXray").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        var widthWithXray = surface.Bounds.Width;
        (Page.Answer, Page.Shows) = (PartAnswers.PayButton, PagePictures.Of(ground: 255, others: 900, other: 20));
        Named<Button>(window, "WorkshopMark").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var fault = Named<Control>(window, "WorkshopFault");
        AssertPanelsCoexistBesideWebSurface(window, surface, xray, fault, widthWithXray);
        Assert.Equal(Page.Surface.Bounds.Size, Named<MarkLayer>(window, "WorkshopMarkLayer").Bounds.Size);
        AssertNoUnintendedWebSurfaceSiblingOverlay(surface);
    });

    private void SeedXrayRun()
    {
        Server.WorkshopRuns =
        [
            new WorkshopRunView("run-1", "demo", "/work/demo", "ready", Detail: null, Home, A.Noon, EndedAt: null, [])
            {
                FrontDoorUrl = "http://localhost:4101",
                OtelEndpoint = "http://127.0.0.1:54102",
            },
        ];
        Server.WorkshopXray = new WorkshopXrayView(
            "run-1",
            "http://localhost:4101",
            "http://127.0.0.1:54102",
            SpanCount: 2,
            [new WorkshopXrayEntryView("GET", "/orders", 200, 14, "0af7651916cd43dd8448eb211c80319c", "src/orders.cs", 42, "List", ["SELECT 1"])]);
    }

    private static void AssertXrayBesideWebSurface(ShellWindow window, WebSurface surface, WorkshopXrayOverlay xray, double initialWidth)
    {
        Assert.True(xray.IsEffectivelyVisible);
        Assert.False(ReferenceEquals(xray.Parent, surface.Parent), "WorkshopXrayOverlay must not share WorkshopSurface's Panel cell (macOS WKWebView covers it).");
        Assert.True(surface.Bounds.Width > 0 && surface.Bounds.Width < initialWidth,
            string.Create(CultureInfo.InvariantCulture, $"WorkshopSurface width {surface.Bounds.Width:0.##} should shrink below {initialWidth:0.##} when X-Ray opens"));

        var surfaceRect = WindowBounds(window, surface);
        var xrayRect = WindowBounds(window, xray);
        Assert.False(surfaceRect.Intersects(xrayRect),
            $"WorkshopXrayOverlay {xrayRect} overlaps WorkshopSurface {surfaceRect}");
        Assert.True(xrayRect.Left >= surfaceRect.Right - 0.5,
            string.Create(CultureInfo.InvariantCulture, $"WorkshopXrayOverlay left {xrayRect.Left:0.##} should sit beside WorkshopSurface right {surfaceRect.Right:0.##}"));
        AssertInsideWindow(window, xrayRect, "WorkshopXrayOverlay");
    }

    private static void AssertPanelsCoexistBesideWebSurface(ShellWindow window, WebSurface surface, WorkshopXrayOverlay xray, Control fault, double widthWithXray)
    {
        AssertXrayBesideWebSurface(window, surface, xray, widthWithXray);
        Assert.True(fault.IsEffectivelyVisible);

        var surfaceRect = WindowBounds(window, surface);
        var xrayRect = WindowBounds(window, xray);
        var faultRect = WindowBounds(window, fault);
        Assert.False(surfaceRect.Intersects(faultRect), $"WorkshopFault {faultRect} overlaps WorkshopSurface {surfaceRect}");
        Assert.False(xrayRect.Intersects(faultRect), $"WorkshopXrayOverlay {xrayRect} overlaps WorkshopFault {faultRect}");
        AssertInsideWindow(window, faultRect, "WorkshopFault");
    }

    private static void AssertNoUnintendedWebSurfaceSiblingOverlay(WebSurface surface)
    {
        var panel = Assert.IsType<Panel>(surface.Parent);
        var offenders = panel.Children
            .OfType<Control>()
            .Where(c => !ReferenceEquals(c, surface) && c is not MarkLayer && c.IsEffectivelyVisible)
            .Select(static c => c.Name ?? c.GetType().Name)
            .ToArray();
        Assert.Empty(offenders);
    }

    private static Rect WindowBounds(ShellWindow window, Control control)
    {
        Assert.True(control.Bounds.Width > 0 && control.Bounds.Height > 0, $"{control.Name ?? control.GetType().Name} should have non-zero size");
        var topLeft = control.TranslatePoint(default, window);
        Assert.True(topLeft.HasValue, $"{control.Name ?? control.GetType().Name} could not be mapped to ShellWindow");
        return new Rect(topLeft.Value, control.Bounds.Size);
    }

    private static void AssertInsideWindow(ShellWindow window, Rect rect, string name)
    {
        Assert.True(rect.Left >= 0 && rect.Top >= 0 && rect.Right <= window.Bounds.Width + 0.5 && rect.Bottom <= window.Bounds.Height + 0.5,
            string.Create(CultureInfo.InvariantCulture, $"{name} {rect} exceeds window bounds {window.Bounds.Width:0.##}x{window.Bounds.Height:0.##}"));
    }
}
