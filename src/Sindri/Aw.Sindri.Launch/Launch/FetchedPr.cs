namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>A PR head fetched into the run's refs.</summary>
/// <param name="Branch">The branch it sits on ('sindri/&lt;instance&gt;/&lt;run&gt;/pr' or 'wf/&lt;slug&gt;/&lt;short run&gt;/pr').</param>
/// <param name="Head">The sha the branch holds.</param>
/// <param name="HeadBranch">The PR's remote head branch name on origin when uniquely resolved and non-protected, else null.</param>
internal sealed record FetchedPr(string Branch, string Head, string? HeadBranch = null);
