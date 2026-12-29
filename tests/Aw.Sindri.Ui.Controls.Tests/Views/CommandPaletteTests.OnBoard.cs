using Avalonia.Controls;
using Avalonia.Input;
using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels.Palette;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>Ctrl+Enter and Cmd+Enter as keys (issue 6088). On a pull request's row plain Enter opens its review page, so only the chord reaches the card.</summary>
public sealed partial class CommandPaletteTests
{
    [Theory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Meta)]
    public Task Command_Enter_on_a_pull_request_shows_its_card_and_the_page_takes_the_focus(RawInputModifiers chord) => OnUi(async () =>
    {
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12))], [], leftBehind: 0, BoardSamples.Github));
        _server.Found["zebra"] = new SearchAnswer([new SearchPull("acme/app", 12, "Zebra", "https://github.com/acme/app/pull/12")], [], []);
        var (window, shell) = await Connected();
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        shell.GoTo(PageId.Agents);
        Settle(window);
        Press(window, Key.K, PhysicalKey.K, _command, "k");
        shell.Palette.Query = "zebra";
        _clock.Advance(CommandPaletteViewModel.SearchDelay);
        await Task.Delay(10, Token);
        Settle(window);

        Press(window, Key.Enter, PhysicalKey.Enter, chord);

        Assert.Equal((false, PageId.Work, "crd_12"), (shell.Palette.IsOpen, shell.CurrentPage, shell.Board.SelectedCard?.Id));
        Assert.Same(Named<Control>(window, "Page"), Focused(window));
    });
}
