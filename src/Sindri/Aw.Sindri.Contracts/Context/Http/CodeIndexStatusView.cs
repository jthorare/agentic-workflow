using Aw.Sindri.Contracts.Projects.Http;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The answer to GET /sindri/code-index/status: one row per repo in the caller's scope, from the index files only (and its Health: stale, building and waiting laid over it).</summary>
/// <param name="Repos">The repos' indexes.</param>
public sealed record CodeIndexStatusView(IReadOnlyList<RepoStatus> Repos)
{
    public IReadOnlyList<RepoHealth> Health { get; init; } = [];
}
