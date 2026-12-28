using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;
using Aw.Sindri.Ui.Views.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>The Workshop in the real shell window with a fake engine: the keyboard does the whole task, keys typed into the web page stay there, and the page is out of the window before it closes.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkshopPageViewTests : FrameHost
{
    private const string Home = "http://localhost:5173/";

    private Task OnWorkshop(Func<ShellWindow, ShellViewModel, Task> body) => OnUi(async () =>
    {
        Web = new FakeWebEngine();
        var (window, shell) = await Connected();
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

        Named<Button>(window, "WorkshopLink").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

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
}
