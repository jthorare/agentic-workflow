namespace Aw.Sindri.Features.MintGatewayToken;

/// <summary>A gateway token, shown once.</summary>
/// <param name="Token">The bearer text for /sindri/gateway/mcp.</param>
/// <param name="Repo">The repo it is scoped to.</param>
/// <param name="ExpiresAt">When it stops working.</param>
internal sealed record MintGatewayTokenResponse(string Token, string Repo, DateTimeOffset ExpiresAt);
