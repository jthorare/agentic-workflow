using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The caller of a facade call.</summary>
/// <param name="Kind">Human, session or service.</param>
/// <param name="Repo">The repo a session is scoped to (X-Sindri-Repo), or null.</param>
/// <param name="Client">The transport.</param>
public sealed record ContextCaller(ContextCallerKind Kind, ContextRepoName? Repo, ContextClient Client);
