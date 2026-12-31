using Aw.Sindri.Contracts.Context.Http;

namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>The repo's state.</summary>
/// <param name="Status">The status.</param>
public sealed record GetRepoStatusResponse(RepoStatus Status);
