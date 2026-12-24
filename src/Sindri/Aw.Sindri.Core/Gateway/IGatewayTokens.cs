using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Gateway;

/// <summary>
/// The short-lived bearer tokens of the gateway endpoint (/sindri/gateway/mcp): each one names one repo, the repo it was minted for. Only the SHA-256 of a token is kept,
/// so a dump of the store can't be replayed. Tokens live in memory: a Sindri restart ends them all, which is the intended lifetime.
/// </summary>
public interface IGatewayTokens
{
    /// <summary>Mints a token for <paramref name="repo"/>.</summary>
    /// <param name="repo">The profiled repo the token is scoped to.</param>
    /// <param name="lifetime">How long it lives.</param>
    /// <returns>The token (shown once) and when it expires.</returns>
    public GatewayGrant Mint(RepoName repo, TimeSpan lifetime);

    /// <summary>The repo a presented token is scoped to.</summary>
    /// <param name="presented">The bearer text, or null.</param>
    /// <returns>The repo, or null for a missing, unknown or expired token.</returns>
    public RepoName? Resolve(string? presented);
}
