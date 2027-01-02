using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A repo the profile names.</summary>
/// <param name="Name">Its short name (the 'repo:' key prefix and the X-Sindri-Repo scope).</param>
/// <param name="Path">The absolute path of its checkout.</param>
public sealed record ContextRepo(ContextRepoName Name, string Path)
{
    /// <summary>The globs of the paths extraction never reads: the built-in secret globs and the profile's 'denyPaths' for this repo.</summary>
    public IReadOnlyList<string> DenyPaths { get; init; } = [];
    /// <summary>The concepts the profile's 'index.concepts' pins for this repo (its own added to the profile's); none by default.</summary>
    public IReadOnlyList<ConceptPin> Concepts { get; init; } = [];
    /// <summary>The pages the profile's 'index.pages' names for this repo (its own added to the profile's); none by default.</summary>
    public IReadOnlyList<PagePin> Pages { get; init; } = [];
    /// <summary>The repo-relative globs of its living docs ('workflow.docs.livingDocs'): files the repo-docs pass indexes beside the doc globs; none by default. The deny globs still win.</summary>
    public IReadOnlyList<string> LivingDocs { get; init; } = [];
    /// <summary>The globs of the paths whose role the repo demotes: a demoted file keeps its code node but implements no feature.</summary>
    public IReadOnlyList<string> DemotePaths { get; init; } = [];
    /// <summary>The roles the profile configures for this repo (<c xml:lang="en">index.ignore</c> and <c xml:lang="en">index.demote</c>), for counting; none by default.</summary>
    public IReadOnlyList<RepoRole> Roles { get; init; } = [];
}
