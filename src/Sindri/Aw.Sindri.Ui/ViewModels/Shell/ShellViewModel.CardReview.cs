using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>A review page that a board card opened (<see cref="ShellViewModel"/>, continued; issue 7055): Back leads to that card, not to the Reviews list.</summary>
internal sealed partial class ShellViewModel
{
    private (string? Board, BoardCardViewModel Card)? _reviewFrom;

    private void OpenCardReview(BoardReviewRequestedEventArgs asked)
    {
        var board = Board.CurrentBoardId();
        OpenReviewPage(asked.Repo, asked.Number);
        if (IsReviews)   // else a sheet with typed text kept the person where they were
        {
            ReviewCameFrom((board, asked.Card));
        }
    }

    private void ReviewCameFrom((string? Board, BoardCardViewModel Card)? from)
    {
        _reviewFrom = from;
        ReviewPage.IsFromCard = from is not null;
    }

    /// <summary>Back and Esc on a review page: to the card that opened it, else to the Reviews list.</summary>
    internal void LeaveReviewPage()
    {
        var from = _reviewFrom;
        CloseReviewPage();
        if (from is not var (board, card) || !OpenBoard())
        {
            return;
        }

        if (Board.Columns.Any(column => column.All.Contains(card)))
        {
            Board.SelectCard(card);
        }
        else if (!card.IsPrOnly && board is not null)
        {
            OpenLinkedCard(board, card.Id);   // another board is shown by now
        }
    }
}
