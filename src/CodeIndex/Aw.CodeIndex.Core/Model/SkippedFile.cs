namespace Aw.CodeIndex.Core.Model;

/// <summary>A code-language path the snapshot left out, kept with why (spec §4.2 'skipped_files'); it has no row in 'files'.</summary>
/// <param name="Path">The repo-relative path.</param>
/// <param name="Reason">Why the snapshot skipped it.</param>
/// <param name="Size">Its size in bytes; null when the tree did not say (a submodule, a blob missing from a promisor clone).</param>
public sealed record SkippedFile(string Path, SkipReason Reason, long? Size);
