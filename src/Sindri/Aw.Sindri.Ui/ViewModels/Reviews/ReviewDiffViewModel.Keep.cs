namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The reader's place across a newer read of the same head (<see cref="ReviewDiffViewModel"/>, continued; #6004).</summary>
internal sealed partial class ReviewDiffViewModel
{
    /// <summary>What is folded and where focus is, to put back after the diff is shown again.</summary>
    /// <returns>The place.</returns>
    internal ReviewDiffPlace Place()
    {
        var groups = new Dictionary<string, bool>(StringComparer.Ordinal);
        var files = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var group in Groups)
        {
            groups[group.Name] = group.IsFolded;
            foreach (var file in group.Files)
            {
                files[file.Path] = file.IsFolded;
            }
        }

        var hunk = FocusedFile is { } focused && FocusedHunk is { } at ? focused.Hunks.ToList().IndexOf(at) : -1;
        return new ReviewDiffPlace(groups, files, FocusedFile?.Path, hunk, FocusedLine?.Key);
    }

    /// <summary>Puts the folds and the focus back; what the shown diff no longer has stays as it started.</summary>
    /// <param name="place">The place read before.</param>
    internal void Restore(ReviewDiffPlace place)
    {
        foreach (var group in Groups)
        {
            if (place.Groups.TryGetValue(group.Name, out var groupFolded))
            {
                group.IsFolded = groupFolded;
            }

            foreach (var file in group.Files)
            {
                if (place.Files.TryGetValue(file.Path, out var folded))
                {
                    file.IsFolded = folded;
                }
            }
        }

        RestoreFocus(place);
    }

    private void RestoreFocus(ReviewDiffPlace place)
    {
        var file = VisibleFiles.FirstOrDefault(f => string.Equals(f.Path, place.FilePath, StringComparison.Ordinal));
        if (file is null)
        {
            return;
        }

        var hunk = file.IsFolded ? null : file.Hunks.ElementAtOrDefault(place.Hunk);
        var line = hunk?.Lines.FirstOrDefault(l => string.Equals(l.Key, place.LineKey, StringComparison.Ordinal));
        (FocusedFile, FocusedHunk, FocusedLine) = (file, hunk, line);
    }
}
