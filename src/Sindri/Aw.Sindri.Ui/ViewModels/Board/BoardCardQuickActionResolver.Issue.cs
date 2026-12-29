namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The menu entry of a card's GitHub issue (<see cref="BoardCardQuickActionResolver"/>, continued).</summary>
internal static partial class BoardCardQuickActionResolver
{
    private static void AddIssueMenuItem(List<BoardCardQuickAction> items, BoardCardViewModel card)
    {
        if (card.CanOpenIssue)
        {
            items.Add(new BoardCardQuickAction(BoardCardQuickActionKind.OpenIssue, Labels.BoardOpenIssue, card.OpenIssueName));
        }
    }
}
