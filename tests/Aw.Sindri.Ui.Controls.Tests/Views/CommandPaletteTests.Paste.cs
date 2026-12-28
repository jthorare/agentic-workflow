using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Agents;
using Aw.Sindri.Ui.Views.Board;
using Aw.Sindri.Ui.Views.Palette;
using Aw.Sindri.Ui.Views.Projects;
using Aw.Sindri.Ui.Views.Shell;
using Aw.Sindri.Ui.Views.Terminal;
using Aw.Sindri.Ui.Views.Work;
using Aw.Sindri.Ui.Views.Workflows;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>A link pasted outside the palette, as keys, and the bold letters as drawn (issue 6088).</summary>
public sealed partial class CommandPaletteTests
{
    private async Task<(ShellWindow Window, ShellViewModel Shell)> WithCard12()
    {
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_12", "In Review", "Retry the upload", BoardSamples.Pr(12))], [], leftBehind: 0, BoardSamples.Github));
        var (window, shell) = await Connected();
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        shell.GoTo(PageId.Agents);
        Settle(window);
        return (window, shell);
    }

    [Fact]
    public Task Command_V_with_a_cards_link_opens_the_card() => OnUi(async () =>
    {
        var (window, shell) = await WithCard12();
        await window.Clipboard!.SetTextAsync("https://github.com/acme/app/pull/12");

        Press(window, Key.V, PhysicalKey.V, _command, "v");
        await Task.Delay(10, Token);
        Settle(window);

        Assert.Equal((PageId.Work, "crd_12"), (shell.CurrentPage, shell.Board.SelectedCard?.Id));
    });

    // the key is raised from the control itself: a connecting terminal and a menu entry get it without the focus being moved there
    [Theory]
    [InlineData("button", "crd_12")]
    [InlineData("text box", null)]
    [InlineData("connecting terminal", null)]
    [InlineData("card's terminal", null)]
    [InlineData("wall pane", null)]
    [InlineData("menu", null)]
    [InlineData("delete question", null)]
    [InlineData("move question", null)]
    public Task A_paste_is_left_to_what_takes_it(string where, string? opened) => OnUi(async () =>
    {
        var (window, shell) = await WithCard12();
        await window.Clipboard!.SetTextAsync("https://github.com/acme/app/pull/12");
        Button button = new();
        MenuItem item = new() { Header = "Rename" };
        var (shown, target) = where switch
        {
            "text box" => Alone(new TextBox()),
            "connecting terminal" => Alone(new TerminalView()),
            "card's terminal" => Alone(new EmbeddedTerminalPane()),
            "wall pane" => InItsBorder(new WallPaneCard()),
            "menu" => (new Menu { Items = { item } }, (Control)item),
            "delete question" => (new StackPanel { Children = { new Border { Classes = { "asks" }, Height = 20 }, button } }, button),
            "move question" => (new StackPanel { Children = { new BoardAdvanceQuestion(), button } }, button),
            _ => Alone(button),
        };
        window.GetVisualDescendants().OfType<ShellView>().Single().Get<Border>("Page").Child = shown;
        Settle(window);

        target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.V, KeyModifiers = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control });
        await Task.Delay(10, Token);
        Settle(window);

        Assert.Equal(opened, shell.Board.SelectedCard?.Id);
    });

    [Fact]
    public Task The_other_systems_paste_keys_read_nothing() => OnUi(async () =>
    {
        var (window, shell) = await WithCard12();
        await window.Clipboard!.SetTextAsync("https://github.com/acme/app/pull/12");

        Press(window, Key.V, PhysicalKey.V, OperatingSystem.IsMacOS() ? RawInputModifiers.Control : RawInputModifiers.Meta, "v");
        await Task.Delay(10, Token);
        Settle(window);

        Assert.Equal((PageId.Agents, (string?)null), (shell.CurrentPage, shell.Board.SelectedCard?.Id));
    });

    private static (Control Shown, Control Target) Alone(Control control) => (control, control);

    // the pane card gives the keys to its own border, above the terminal it holds
    private static (Control Shown, Control Target) InItsBorder(WallPaneCard card) => (card, card.FindControl<Border>("PaneCardBorder")!);

    // what changes while the clipboard is being read
    [Theory]
    [InlineData("nothing", "crd_12")]
    [InlineData("a text box took the keys", null)]
    [InlineData("a layer opened", null)]
    [InlineData("the read failed", null)]
    public Task The_paste_is_asked_about_again_after_the_read(string change, string? opened) => OnUi(async () =>
    {
        var (window, shell) = await WithCard12();
        var view = window.GetVisualDescendants().OfType<ShellView>().Single();
        TextBox box = new();
        view.Get<Border>("Page").Child = box;
        Settle(window);
        TaskCompletionSource<string?> read = new();

        var paste = view.OpenPasted(shell, () => read.Task);
        if (string.Equals(change, "a text box took the keys", StringComparison.Ordinal))
        {
            box.Focus();
        }
        else if (string.Equals(change, "a layer opened", StringComparison.Ordinal))
        {
            shell.Palette.Open();
        }

        if (string.Equals(change, "the read failed", StringComparison.Ordinal))
        {
            read.SetException(new TimeoutException());
        }
        else
        {
            read.SetResult("https://github.com/acme/app/pull/12");
        }

        await paste;
        Settle(window);

        Assert.Equal(opened, shell.Board.SelectedCard?.Id);
    });

    [Theory]
    [InlineData("RunInputForm")]
    [InlineData("WorkflowDeleteConfirm")]
    [InlineData("EditConfirm")]
    [InlineData("EditorAsksSave")]
    [InlineData("ProjectRemoveAsk")]
    [InlineData("DetailMergeQuestion")]
    public Task A_view_that_asks_is_marked(string name) => OnUi(() =>
    {
        Control view = name switch
        {
            "RunInputForm" or "WorkflowDeleteConfirm" => new WorkflowsPage(),
            "EditConfirm" => new GraphEditBar(),
            "EditorAsksSave" => new WorkflowEditorSheet(),
            "ProjectRemoveAsk" => new ProjectSheetView(),
            _ => new BoardCardDetailPanel(),
        };

        Assert.Contains("asks", view.FindControl<Control>(name)!.Classes);
        return Task.CompletedTask;
    });

    [Fact]
    public Task The_typed_letters_are_drawn_bold_and_the_whole_title_is_read() => OnUi(async () =>
    {
        var (window, shell) = await WithCard12();
        Press(window, Key.K, PhysicalKey.K, _command, "k");

        shell.Palette.Query = "upload";
        Settle(window);

        var title = window.GetVisualDescendants().OfType<MarkedText>().First(t => t.IsEffectivelyVisible && string.Equals(t.Full, "Retry the upload", StringComparison.Ordinal));
        Assert.Equal(("upload", "Retry the upload"), (string.Concat(title.Inlines!.OfType<Run>().Where(r => r.FontWeight == FontWeight.Bold).Select(r => r.Text)), AutomationProperties.GetName(title)));
    });
}
