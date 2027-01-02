namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The diff's files that fold, their Viewed marks and the start state of a big diff (<see cref="ReviewDiffViewModel"/>, continued; #5525 R2).</summary>
internal sealed partial class ReviewDiffViewModel
{
    /// <summary>Opens a file for reading (a click in the tree): its group opens, the file unfolds, and the flat list has its rows.</summary>
    /// <param name="path">The file's path.</param>
    /// <returns>True when the file is in the diff.</returns>
    internal bool RevealFile(string path)
    {
        var group = Groups.FirstOrDefault(g => g.Files.Any(f => string.Equals(f.Path, path, StringComparison.Ordinal)));
        if (group is null)
        {
            return false;
        }

        group.IsFolded = false;
        group.Files.First(f => string.Equals(f.Path, path, StringComparison.Ordinal)).IsFolded = false;
        return true;
    }

    // A folder's Viewed box: every file under it is marked or cleared, the flat list is built once, and the page hears one change.
    private void OnFolderViewed(object? sender, ReviewFolderViewedEventArgs e)
    {
        _bulk = true;
        try
        {
            foreach (var file in e.Files)
            {
                file.IsViewed = e.Viewed;
            }
        }
        finally
        {
            _bulk = false;
        }

        _rows.ResetTo(ReviewDiffRows.Of(Groups, _findings, _threads));
        Tree.Refresh();
        ViewedChanged?.Invoke(this, EventArgs.Empty);
    }

    // The start state of every file, before anything listens: Viewed where the stored stamp still matches, and folded where the file is Viewed or the files before it fill the budget (ReviewAutoFold). Files of a folded group count too, so opening that group never shows a wall of open files.
    // Returns how many files the budget folded.
    private static int StartFolds(List<ReviewDiffGroupViewModel> groups, IReadOnlyDictionary<string, string>? viewed)
    {
        var open = new List<ReviewDiffFileViewModel>();
        foreach (var group in groups)
        {
            foreach (var file in group.Files)
            {
                var isViewed = viewed is not null && viewed.TryGetValue(file.Path, out var stamp) && string.Equals(stamp, file.Fingerprint, StringComparison.Ordinal);
                file.Start(isViewed, folded: isViewed);
                if (!isViewed)
                {
                    open.Add(file);
                }
            }
        }

        var folds = ReviewAutoFold.Folds([.. open.Select(static f => f.DiffLines)]);
        for (var i = 0; i < open.Count; i++)
        {
            open[i].IsFolded = folds[i];
        }

        return folds.Count(static f => f);
    }
}
