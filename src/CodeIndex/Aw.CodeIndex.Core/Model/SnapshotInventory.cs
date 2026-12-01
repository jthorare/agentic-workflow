using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Core.Model;

/// <summary>The kept files of a commit and a count per skip reason (spec §5.1). A skipped entry is only counted, except a code-language path, which is also listed in <see cref="SkippedFiles"/> (path, reason, size; never its text).</summary>
/// <param name="Commit">The commit it describes.</param>
/// <param name="Files">The kept regular files, in path order.</param>
/// <param name="Skipped">How many entries were skipped, per reason; a reason with none is absent.</param>
public sealed record SnapshotInventory(CommitSha Commit, IReadOnlyList<SnapshotFile> Files, IReadOnlyDictionary<SkipReason, int> Skipped)
{
    /// <summary>The skipped entries whose path has a code language, with their reason and size, in path order (spec §4.2 'skipped_files'); the rest are only counted in <see cref="Skipped"/>.</summary>
    public IReadOnlyList<SkippedFile> SkippedFiles { get; init; } = [];
}
