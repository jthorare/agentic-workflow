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
using Aw.Sindri.Ui.Views.Shell;
using Aw.Sindri.Ui.Views.Terminal;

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
            "menu" => (new Menu { Items = { item } }, (Control)item),
            "delete question" => (new StackPanel { Children = { new Border { Name = "WorkflowDeleteConfirm", Height = 20 }, button } }, button),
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
