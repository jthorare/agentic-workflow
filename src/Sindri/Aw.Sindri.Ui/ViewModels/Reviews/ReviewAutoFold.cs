namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>
/// Which files of a big diff start folded (#5525 R2). A file starts open while the files before it hold fewer than <see cref="Budget"/> diff lines in all, so the top of a big PR reads at once
/// and the rest opens on a click. The first file is always open. The panel draws only the rows in view, but an open file still costs its rows in the list.
/// </summary>
internal static class ReviewAutoFold
{
    /// <summary>The diff lines open files may hold before the next file starts folded.</summary>
    internal const int Budget = 1500;

    /// <summary>For each file in reading order, whether it starts folded.</summary>
    /// <param name="lines">The diff lines of each file that would otherwise start open.</param>
    /// <returns>One flag per file: true when it starts folded.</returns>
    internal static bool[] Folds(IReadOnlyList<int> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var folds = new bool[lines.Count];
        long total = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            folds[i] = total >= Budget;
            total += lines[i];
        }

        return folds;
    }
}
