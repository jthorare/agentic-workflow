using Aw.Sindri.Contracts.Connections.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The registration.</summary>
/// <param name="Repo">The repo it scopes to.</param>
/// <param name="Checkout">Its main checkout, where the command runs (Claude Code keys local scope by directory).</param>
/// <param name="Arguments">The claude CLI's arguments.</param>
/// <param name="Applied">True when it was written.</param>
/// <param name="Providers">One result per requested provider.</param>
public sealed record RegisterMcpResponse(
    RepoName Repo,
    string Checkout,
    IReadOnlyList<string> Arguments,
    bool Applied,
    IReadOnlyList<ProviderResult> Providers);
