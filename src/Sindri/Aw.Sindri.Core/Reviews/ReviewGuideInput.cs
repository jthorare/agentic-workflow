using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Core.Reviews;

/// <summary>The PR metadata and changed files passed to <see cref="IReviewGuideClassifier"/>.</summary>
/// <param name="Title">The pull request title.</param>
/// <param name="Body">The pull request description, if any.</param>
/// <param name="Files">The changed files at the PR's current head.</param>
public sealed record ReviewGuideInput(string Title, string? Body, IReadOnlyList<PullFile> Files);
