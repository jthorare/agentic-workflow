using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Where one mapped repo stood when a map version was built (table map_version_head): the commit the build read and whether the default branch held it.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Commit">The commit, 7 to 40 lowercase hex characters.</param>
/// <param name="OnDefault">Whether that commit was on the repo's default branch.</param>
public sealed partial record MapHead(ContextRepoName Repo, string Commit, bool OnDefault)
{
    public string? IndexCommit { get; init; }
}
