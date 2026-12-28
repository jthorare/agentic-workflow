namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>"Review" was pressed on a card: the page of this pull request is asked for (issue 7055).</summary>
internal sealed class BoardReviewRequestedEventArgs(BoardCardViewModel card, string repo, int number) : EventArgs
{
    /// <summary>The card, which Back leads to.</summary>
    public BoardCardViewModel Card { get; } = card;

    /// <summary>owner/name.</summary>
    public string Repo { get; } = repo;

    /// <summary>The pull request number.</summary>
    public int Number { get; } = number;
}
