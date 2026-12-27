namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The findings drawn under their lines (<see cref="ReviewDiffViewModel"/>, continued; issue 6742).</summary>
internal sealed partial class ReviewDiffViewModel
{
    private ReviewFindingPlaces _findings = ReviewFindingPlaces.None;

    /// <summary>Draws each finding under its line, and opens the file that holds one. Only the rows of the files concerned change.</summary>
    /// <param name="findings">The findings of the head on screen.</param>
    /// <returns>Those whose line the diff does not show.</returns>
    internal IReadOnlyList<ReviewFindingViewModel> ShowFindings(IReadOnlyList<ReviewFindingViewModel> findings)
    {
        var files = Groups.SelectMany(static g => g.Files).GroupBy(static f => f.Path, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);
        List<ReviewFindingViewModel> placed = [.. findings.Where(f => IsInDiff(f, files))];
        HashSet<string> changed = new(_findings.Paths, StringComparer.Ordinal);
        _findings = new ReviewFindingPlaces(placed);
        changed.UnionWith(_findings.Paths);
        foreach (var path in changed)
        {
            var file = files[path];
            file.FindingsNote = Labels.ReviewFindingsNote(placed.Count(f => string.Equals(f.Path, path, StringComparison.Ordinal)));
            if (_findings.Paths.Contains(path))
            {
                Open(file);
            }

            PatchRows(file);
        }

        return [.. findings.Except(placed)];
    }

    // why: not Redraw, which replaces every row of the file: the lines being read keep their rows, so the page stays where they are
    private void PatchRows(ReviewDiffFileViewModel file)
    {
        var at = IndexOf(r => r is ReviewDiffFileRow row && ReferenceEquals(row.File, file), 0);
        if (at >= 0)
        {
            _rows.Patch(at, End(at + 1, static r => r is ReviewDiffFileRow or ReviewDiffGroupRow) - at, ReviewDiffRows.File(file, _findings));
        }
    }

    private static bool IsInDiff(ReviewFindingViewModel finding, Dictionary<string, ReviewDiffFileViewModel> files) =>
        finding is { Path: { } path, Line: { } line } && files.TryGetValue(path, out var file) && file.Hunks.Any(h => h.Lines.Any(l => l.NewNumber == line));

    // why: a finding in a folded file or group would not be seen; a file marked Viewed stays folded, and its header says how many it holds
    private void Open(ReviewDiffFileViewModel file)
    {
        Groups.First(g => g.Files.Contains(file)).IsFolded = false;
        if (!file.IsViewed)
        {
            file.IsFolded = false;
        }
    }
}
