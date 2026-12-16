using Aw.CodeIndex.Core.Values;

namespace Aw.CodeIndex.Core.Model;

/// <summary>What a branch changes: the files from the merge base of the two refs to the head, as 'git diff base...head' lists them.</summary>
/// <param name="Base">The merge base the diff starts from.</param>
/// <param name="Head">The head commit.</param>
/// <param name="Files">The changed files in path order.</param>
public sealed record RepoChanges(CommitSha Base, CommitSha Head, IReadOnlyList<ChangedFile> Files);
