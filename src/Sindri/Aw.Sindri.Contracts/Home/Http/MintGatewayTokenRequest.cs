namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Mints a gateway token (POST /sindri/gateway/tokens, 'sindri gateway token'): the owner's. The directory must sit inside a profiled repo; the token is scoped to that repo.</summary>
/// <param name="Pwd">The caller's working directory, absolute.</param>
public sealed record MintGatewayTokenRequest(string Pwd);
