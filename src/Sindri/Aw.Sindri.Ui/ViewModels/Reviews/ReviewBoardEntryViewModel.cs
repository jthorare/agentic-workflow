namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One entry of the Reviews sidebar: Needs My Review or My PRs, with the number of PRs behind it.</summary>
internal sealed class ReviewBoardEntryViewModel : ObservableObject
{
    internal ReviewBoardEntryViewModel(ReviewBoard board)
    {
        Board = board;
        Title = board == ReviewBoard.NeedsMyReview ? Labels.ReviewsBoardNeeds : Labels.ReviewsBoardMine;
        AutomationName = Title;
    }

    /// <summary>Which entry this is.</summary>
    internal ReviewBoard Board { get; }

    /// <summary>"Needs My Review" or "My PRs".</summary>
    public string Title { get; }

    /// <summary>The PRs in this entry.</summary>
    public int Count
    {
        get;
        internal set
        {
            Set(ref field, value);
            AutomationName = Labels.ReviewsBoardName(Title, value, IsSelected);
        }
    }

    /// <summary>True for the entry whose queue shows.</summary>
    public bool IsSelected
    {
        get;
        internal set
        {
            Set(ref field, value);
            AutomationName = Labels.ReviewsBoardName(Title, Count, value);
        }
    }

    /// <summary>The entry's screen-reader name: the title, the count and whether it is the one shown.</summary>
    public string AutomationName { get; private set => Set(ref field, value); }
}
