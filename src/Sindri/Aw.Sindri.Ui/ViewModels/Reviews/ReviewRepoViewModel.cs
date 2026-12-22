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

    /// <summary>How many PRs of the heading were updated since the viewer opened them.</summary>
    public int UpdatedCount { get; private set; }

    /// <summary>"2 updated"; empty when none.</summary>
    public string UpdatedText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when at least one PR was updated since it was opened.</summary>
    public bool HasUpdated => UpdatedCount > 0;

    /// <summary>The repo's PRs, newest activity first.</summary>
    public ObservableCollection<ReviewRowViewModel> Rows { get; } = [];

    /// <summary>Shows the count and the fold the page holds.</summary>
    /// <param name="count">The PRs.</param>
    /// <param name="folded">Whether the heading is folded.</param>
    /// <param name="updated">How many of its PRs have a head the viewer has not opened (#5525 R2).</param>
    internal void Show(int count, bool folded, int updated = 0)
    {
        UpdatedCount = updated;
        UpdatedText = updated > 0 ? Labels.ReviewsUpdatedCount(updated) : string.Empty;
        OnChanged(nameof(UpdatedCount));
        OnChanged(nameof(HasUpdated));
        var foldChanged = IsFolded != folded;
        (Count, IsFolded) = (count, folded);
        OnChanged(nameof(Count));
        if (foldChanged)
        {
            OnChanged(nameof(IsFolded));
            OnChanged(nameof(IsOpen));
            OnChanged(nameof(FoldGlyph));
        }

        AutomationName = Labels.ReviewsRepoName(Repo, count, folded) + (updated > 0 ? ", " + UpdatedText : string.Empty);
    }
}
