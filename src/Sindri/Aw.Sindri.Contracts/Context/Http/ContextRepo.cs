using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A repo the profile names.</summary>
/// <param name="Name">Its short name (the 'repo:' key prefix and the X-Sindri-Repo scope).</param>
/// <param name="Path">The absolute path of its checkout.</param>
public sealed record ContextRepo(ContextRepoName Name, string Path)
{
    public IReadOnlyList<string> DenyPaths { get; init; } = PathDenylist.Defaults;
    public IReadOnlyList<ConceptPin> Concepts { get; init; } = [];
    public IReadOnlyList<PagePin> Pages { get; init; } = [];
    public IReadOnlyList<string> LivingDocs { get; init; } = [];
    public IReadOnlyList<string> DemotePaths { get; init; } = [];
    public IReadOnlyList<RepoRole> Roles { get; init; } = [];
}
