namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A gateway token, shown once.</summary>
/// <param name="Token">The bearer text for /sindri/gateway/mcp.</param>
/// <param name="Repo">The repo it is scoped to.</param>
/// <param name="ExpiresAt">When it stops working.</param>
public sealed record MintGatewayTokenResponse(string Token, string Repo, DateTimeOffset ExpiresAt)
{
    /// <inheritdoc />
    public override string ToString() => "MintGatewayTokenResponse(hidden)";
}
