using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>"Review" on a card, pressed with the mouse in the whole window: Sindri's own page of that pull request, and back to the card (issue 7055).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardReviewViewTests : FrameHost
{
    private static readonly BoardCardView _login = BoardSamples.Card("crd_1", "In Review", "Fix the login", BoardSamples.Pr(42));

    private static readonly BoardCardView _export = BoardSamples.Card("crd_2", "In Review", "Export the list", BoardSamples.Pr(43, "Export the list"));

    [Fact]
    public Task Review_opens_the_page_of_the_cards_pull_request() => OnBoard([_login, _export], async (window, shell) =>
    {
        Click(window, ReviewOf(window, "crd_2"));
        await Until(window, () => shell.IsReviewPageShown);

        Assert.Equal([("acme/app", 43)], Server.ReviewPageReads);
    });

    [Fact]
    public Task Back_leads_to_the_card_that_Review_was_pressed_on() => OnBoard([_login, _export], async (window, shell) =>
    {
        Click(window, ReviewOf(window, "crd_2"));
        await Until(window, () => shell.IsReviewPageShown);

        Click(window, window.GetVisualDescendants().OfType<Button>().Single(static b => b.Name is "ReviewBack" or "ReviewBackFromState" && b.IsEffectivelyVisible));
        await Until(window, () => shell.IsBoardShown);

        Assert.Equal((PageId.Work, "crd_2", false), (shell.CurrentPage, shell.Board.SelectedCard?.Id, shell.IsReviewPageShown));
    });

    private static Button ReviewOf(Window window, string card) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.DataContext is BoardCardViewModel shown && string.Equals(shown.Id, card, StringComparison.Ordinal)
            && b.Content is string text && text.StartsWith("Review", StringComparison.Ordinal));

    private static void Click(Window window, Control control)
    {
        control.BringIntoView();
        Settle(window);
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private Task OnBoard(BoardCardView[] cards, Func<Window, ShellViewModel, Task> body) => OnUi(async () =>
    {
        Server.SeedBoards(BoardSamples.Board(cards, [], leftBehind: 0, BoardSamples.Github));
        var (window, shell) = await Connected(width: 1600, height: 1000);
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        Settle(window);
        await body(window, shell);
    });
}
