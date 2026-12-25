namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>Where the reader is in a diff: what is folded, by group name and file path, and the focused file, hunk and line.</summary>
/// <param name="Groups">Folded or not, by group name.</param>
/// <param name="Files">Folded or not, by file path.</param>
/// <param name="FilePath">The focused file; null when none.</param>
/// <param name="Hunk">The focused hunk's place in its file; -1 when none.</param>
/// <param name="LineKey">The focused line's key; null when none.</param>
internal sealed record ReviewDiffPlace(IReadOnlyDictionary<string, bool> Groups, IReadOnlyDictionary<string, bool> Files, string? FilePath, int Hunk, string? LineKey);
