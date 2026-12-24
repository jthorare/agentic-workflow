namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>A folder's Viewed box was set (#5525 R2).</summary>
/// <param name="files">The files under the folder.</param>
/// <param name="viewed">True to mark them Viewed, false to clear them.</param>
internal sealed class ReviewFolderViewedEventArgs(IReadOnlyList<ReviewDiffFileViewModel> files, bool viewed) : EventArgs
{
    /// <summary>The files under the folder.</summary>
    public IReadOnlyList<ReviewDiffFileViewModel> Files { get; } = files;

    /// <summary>True to mark them Viewed, false to clear them.</summary>
    public bool Viewed { get; } = viewed;
}
