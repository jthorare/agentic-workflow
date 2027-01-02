using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Where one mapped repo stood when a map version was built (table map_version_head): the commit the build read and whether the default branch held it.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Commit">The commit, 7 to 40 lowercase hex characters.</param>
/// <param name="OnDefault">Whether that commit was on the repo's default branch.</param>
public sealed record MapHead(ContextRepoName Repo, string Commit, bool OnDefault)
{
    /// <summary>The commit of the code index the build resolved this repo's symbol citations against; null when no index held the build's commit (missing, still building, or at another commit), and for a version built before the column existed (#1704).</summary>
    public string? IndexCommit { get; init; }
}
