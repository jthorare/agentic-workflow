using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Reviews;

/// <summary>What Context holds for the Reviews list.</summary>
/// <param name="Pulls">The open PR records of the repos in <c language="text">context.sources.github.repos</c> the caller may read.</param>
/// <param name="Github">The GitHub source's state, or null when no GitHub source is configured.</param>
/// <param name="Library">The library's state.</param>
public sealed record ReviewFactsSnapshot(IReadOnlyList<ReviewPull> Pulls, ProjectSourceFreshness? Github, ReviewLibraryFacts Library)
{
    /// <summary>The boards' repos ("owner/name") whose pull requests Sindri can read with the GitHub it has and doesn't: they aren't in <c language="text">context.sources.github.repos</c>. Empty while GitHub isn't connected.</summary>
    public IReadOnlyList<string> Unread { get; init; } = [];

    /// <summary>The repos in <c language="text">context.sources.github.repos</c>: the ones whose open pull requests <see cref="Pulls"/> holds.</summary>
    public IReadOnlyList<string> ReadRepos { get; init; } = [];
}
