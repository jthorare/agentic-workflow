using System.Collections.ObjectModel;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One repo heading of the Reviews queue with its PRs. A refresh updates it in place, so a fold or a focus stays.</summary>
internal sealed class ReviewRepoViewModel : ObservableObject
{
    internal ReviewRepoViewModel(string repo)
    {
        Repo = repo;
        AutomationName = Labels.ReviewsRepoName(repo, 0, folded: false);
    }

    /// <summary>owner/name.</summary>
    public string Repo { get; }

    /// <summary>The repo's PRs in this queue.</summary>
    public int Count { get; private set; }

    /// <summary>True while the heading is folded: its PRs are not drawn.</summary>
    public bool IsFolded { get; private set; }

    /// <summary>True while the PRs are drawn.</summary>
    public bool IsOpen => !IsFolded;

    /// <summary>"▾" open, "▸" folded.</summary>
    public string FoldGlyph => IsFolded ? Labels.FoldFolded : Labels.FoldOpen;

    /// <summary>The heading's screen-reader name: the repo, the count and the fold.</summary>
    public string AutomationName { get; private set => Set(ref field, value); }

    /// <summary>The repo's PRs, newest activity first.</summary>
    public ObservableCollection<ReviewRowViewModel> Rows { get; } = [];

    /// <summary>Shows the count and the fold the page holds.</summary>
    /// <param name="count">The PRs.</param>
    /// <param name="folded">Whether the heading is folded.</param>
    internal void Show(int count, bool folded)
    {
        var foldChanged = IsFolded != folded;
        (Count, IsFolded) = (count, folded);
        OnChanged(nameof(Count));
        if (foldChanged)
        {
            OnChanged(nameof(IsFolded));
            OnChanged(nameof(IsOpen));
            OnChanged(nameof(FoldGlyph));
        }

        AutomationName = Labels.ReviewsRepoName(Repo, count, folded);
    }
}
