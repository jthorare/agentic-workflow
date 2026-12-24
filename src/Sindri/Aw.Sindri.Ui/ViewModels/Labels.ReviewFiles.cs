using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Files pane of the review page, its folder tree, Viewed boxes and the updated flags of the queue (#5525 R2).</summary>
internal static partial class Labels
{
    /// <summary>The Viewed box's word.</summary>
    internal const string ReviewViewed = "Viewed";

    /// <summary>The tree's screen-reader name.</summary>
    internal const string ReviewTreeName = "Changed files";

    /// <summary>A file's fold button: "Fold src/A.cs" or "Unfold src/A.cs".</summary>
    /// <param name="path">The file.</param>
    /// <param name="folded">Whether it is folded now.</param>
    /// <returns>The words.</returns>
    internal static string ReviewFoldFileName(string path, bool folded) => (folded ? "Unfold " : "Fold ") + path;

    /// <summary>A file's Viewed box: "Viewed src/A.cs".</summary>
    /// <param name="path">The file.</param>
    /// <returns>The words.</returns>
    internal static string ReviewViewedFileName(string path) => "Viewed " + path;

    /// <summary>A tree row's name: a file or a folder with how many of its files are Viewed.</summary>
    /// <param name="path">The path.</param>
    /// <param name="isFolder">True for a folder.</param>
    /// <param name="expanded">Whether a folder shows what it holds.</param>
    /// <param name="viewed">Files Viewed under it (1 or 0 for a file).</param>
    /// <param name="total">Files under it.</param>
    /// <returns>The words.</returns>
    internal static string ReviewTreeRowName(string path, bool isFolder, bool expanded, int viewed, int total) =>
        isFolder ? string.Create(CultureInfo.InvariantCulture, $"Folder {path}, {(expanded ? "open" : "folded")}, {viewed} of {total} files viewed") : path + (viewed > 0 ? ", viewed" : string.Empty);

    /// <summary>A folder row's count of Viewed files: "2/5"; empty when none or all are.</summary>
    /// <param name="viewed">Files Viewed under it.</param>
    /// <param name="total">Files under it.</param>
    /// <returns>The words.</returns>
    internal static string ReviewTreeViewedCount(int viewed, int total) => viewed > 0 && viewed < total ? string.Create(CultureInfo.InvariantCulture, $"{viewed}/{total}") : string.Empty;

    /// <summary>The line above the diff when files start folded: "12 of 200 files start folded to keep the diff light".</summary>
    /// <param name="folded">Files that started folded.</param>
    /// <param name="total">Files in the diff.</param>
    /// <returns>The words.</returns>
    internal static string ReviewAutoFolded(int folded, int total) => string.Create(CultureInfo.InvariantCulture, $"{folded} of {total} files start folded to keep this diff light. Open one to read it.");

    /// <summary>The repo heading's count of PRs whose head moved since the viewer opened them: "2 updated".</summary>
    /// <param name="count">How many.</param>
    /// <returns>The words.</returns>
    internal static string ReviewsUpdatedCount(int count) => string.Create(CultureInfo.InvariantCulture, $"{count} updated");

    /// <summary>A row's dot, for a screen reader and a tooltip.</summary>
    internal const string ReviewsUpdatedName = "updated since you opened it";
}
