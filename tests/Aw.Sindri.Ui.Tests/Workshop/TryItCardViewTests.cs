using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Worktrees;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workshop;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>"Try it" on a card's page (issue 7050): there with a worktree, gone without one, and one press opens the Workshop.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class TryItCardViewTests : FrameHost
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_card_offers_Try_it_only_with_a_worktree(bool hasWorktree) => OnUi(async () =>
    {
        Server.SeedWorktrees(new WorktreeView("wt_1", "/work/wt", "demo", "b", "git_worktree", Reclaimable: false, Tracked: true, Dirty: false, Merged: false, Missing: false, "human"));
        var card = BoardSamples.Card("crd_1", "To Do", "Plan the route");
        Server.SeedBoards(BoardSamples.Board([hasWorktree ? card with { Worktrees = ["wt_1"] } : card], [], leftBehind: 0, BoardSamples.Github));
        var (window, shell) = await Connected();
        _ = shell.OpenBoard();
        shell.Board.OpenLinked(BoardSamples.Typical.Board.Id, "crd_1");
        await Until(window, () => shell.Board.SelectedCard is not null);
        Settle(window);

        Assert.Equal(hasWorktree, Visible(window, "DetailTryItButton"));
        if (!hasWorktree)
        {
            return;
        }

        Frame(window, "card", "try-");
        Named<Button>(window, "DetailTryItButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.CurrentPage == PageId.Workshop && shell.Workshop.TryIt is { Stage: TryStage.NoFile or TryStage.Error });

        Assert.Equal("Plan the route", shell.Workshop.TryIt?.CardTitle);
    });
}
