namespace Aw.Sindri.Core.Gateway;

/// <summary>One minted gateway token.</summary>
/// <param name="Token">The bearer text: 256 random bits, base64url. Never stored or logged by Sindri.</param>
/// <param name="ExpiresAt">When the token stops working.</param>
public sealed record GatewayGrant(string Token, DateTimeOffset ExpiresAt);
