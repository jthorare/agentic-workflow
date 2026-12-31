using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.ReviewPage;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>"Review" on a card, pressed with the mouse in the whole window: Sindri's own page of that pull request, and back to the card (issue 7055).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardReviewViewTests : FrameHost
{
    private static readonly BoardCardView _login = BoardSamples.Card("crd_1", "In Review", "Fix the login", BoardSamples.Pr(42));

    private static readonly BoardCardView _reviewed = BoardSamples.Card("crd_3", "In Review", "Page the order list", BoardSamples.Pr(2071, "Page the order list") with { Pr = "acme/api#2071" });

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

        Click(window, window.GetVisualDescendants().OfType<Button>().Single(static b => b.Name?.StartsWith("ReviewBack", StringComparison.Ordinal) == true && b.IsEffectivelyVisible));
        await Until(window, () => shell.IsBoardShown);

        Assert.Equal((PageId.Work, "crd_2", false), (shell.CurrentPage, shell.Board.SelectedCard?.Id, shell.IsReviewPageShown));
    });

    [Fact]
    public Task Esc_leads_to_the_card_as_Back_does() => OnBoard([_login, _reviewed], async (window, shell) =>
    {
        // the commit that the served Reviews list has for this pull request
        ReviewFindingsRun.Serve(Server, "succeeded", head: new string('a', 40), findings: [ReviewFindingsRun.Finding("src/a.cs", 1, "issue", "Wrong"), ReviewFindingsRun.Finding("src/a.cs", 2, "issue", "Wrong")]);
        await shell.Board.Refresh(shell.Health.ApiUrl()!, Token);
        await Until(window, () => string.Equals(ReviewOf(window, "crd_3").Content as string, "Review · 2 findings", StringComparison.Ordinal));
        FrameFile.Save(window, "card-review-button");
        Click(window, ReviewOf(window, "crd_3"));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready);
        FrameFile.Save(window, "card-review-page");

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Until(window, () => !shell.IsReviewPageShown);

        Assert.Equal((PageId.Work, true, "crd_3"), (shell.CurrentPage, shell.IsBoardShown, shell.Board.SelectedCard?.Id));
    });

    [Fact]
    public Task With_several_pull_requests_a_menu_asks_which_one_first() => OnBoard([_login], async (window, shell) =>
    {
        Server.CardReplies = new CardReplyDetailView(Links: [new CardLinkView("pr", "acme/app#42"), new CardLinkView("pr", "acme/app#40")]);
        var review = ReviewOf(window, "crd_1");
        Click(window, review);
        await Until(window, () => FlyoutBase.GetAttachedFlyout(review) is { IsOpen: true });
        FrameFile.Save(window, "card-review-pick");
        var openedBeforeThePick = shell.IsReviewPageShown;

        var older = Assert.IsType<MenuFlyout>(FlyoutBase.GetAttachedFlyout(review)).Items.OfType<MenuItem>().Last();
        older.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(window, () => shell.IsReviewPageShown);

        Assert.False(openedBeforeThePick);
        Assert.Equal([("acme/app", 40)], Server.ReviewPageReads);
    });

    [Fact]
    public Task A_page_opened_elsewhere_goes_back_to_the_Reviews_list() => OnBoard([_login], async (window, shell) =>
    {
        Click(window, ReviewOf(window, "crd_1"));
        await Until(window, () => shell.IsReviewPageShown);
        var fromCard = shell.ReviewPage.BackText;

        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        var fromLink = shell.ReviewPage.BackText;
        shell.ReviewPage.GoBack();

        Assert.Equal(("← Card", "← Reviews", PageId.Reviews, false), (fromCard, fromLink, shell.CurrentPage, shell.IsReviewPageShown));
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
