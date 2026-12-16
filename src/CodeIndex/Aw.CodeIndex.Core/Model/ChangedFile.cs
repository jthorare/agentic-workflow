namespace Aw.CodeIndex.Core.Model;

/// <summary>One file a diff touches, as it stands at the diff's head.</summary>
/// <param name="Path">The repo-relative path at the head (the new path of a rename).</param>
/// <param name="Deleted">True when the head no longer has the file.</param>
/// <param name="AddedLines">The head's line numbers (1-based, ascending) the diff adds or rewrites; empty for a deleted file or a pure rename.</param>
public sealed record ChangedFile(string Path, bool Deleted, IReadOnlyList<int> AddedLines);
