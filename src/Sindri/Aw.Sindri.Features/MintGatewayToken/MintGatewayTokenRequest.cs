using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.MintGatewayToken;

/// <summary>Mints a gateway token (POST /sindri/gateway/tokens, 'sindri gateway token'): the owner's. The directory must sit inside a profiled repo; the token is scoped to that repo.</summary>
/// <param name="Pwd">The caller's working directory, absolute.</param>
internal sealed record MintGatewayTokenRequest(string Pwd) : ICommand<MintGatewayTokenResponse>;
