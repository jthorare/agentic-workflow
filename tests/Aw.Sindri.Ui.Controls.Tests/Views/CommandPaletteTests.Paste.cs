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
using Aw.Sindri.Ui.Views.Palette;
using Aw.Sindri.Ui.Views.Shell;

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
