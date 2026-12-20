namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>One folder or file of the Files pane's tree (#5525 R2).</summary>
/// <param name="Name">What the row shows: a file's name, or a folder's name where a run of folders that each hold only one folder reads as one ("src/Sindri/Ui").</param>
/// <param name="Path">The file's path, or the folder's path with no trailing slash.</param>
/// <param name="IsFolder">True for a folder.</param>
/// <param name="Children">A folder's folders first, then its files, each A to Z; empty for a file.</param>
/// <param name="Files">The paths of every file under it; a file's own path for a file.</param>
internal sealed record ReviewFileTreeNode(string Name, string Path, bool IsFolder, IReadOnlyList<ReviewFileTreeNode> Children, IReadOnlyList<string> Files);
