namespace Aw.Sindri.Core.Reviews;

/// <summary>Classifies a PR's changed files into importance-ordered review sections (backed by Jev 1.16 in Host, with heuristic fallback).</summary>
public interface IReviewGuideClassifier
{
    /// <summary>Builds a review guide for the PR's changed files, or returns null when the PR has no files.</summary>
    /// <param name="input">The PR title, body and changed files.</param>
    /// <param name="cancellationToken">Cancels the classification.</param>
    /// <returns>The review guide, or null.</returns>
    public ValueTask<ReviewGuide?> Classify(ReviewGuideInput input, CancellationToken cancellationToken);
}
