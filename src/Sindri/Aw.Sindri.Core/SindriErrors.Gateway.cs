using Aw.Kernel;

namespace Aw.Sindri.Core;

/// <summary>The gateway endpoint's error codes, split out of SindriErrors for its file-length limit.</summary>
public static partial class SindriErrors
{
    /// <summary>SND-GATEWAY-001: the gateway endpoint is off (profile key harness.gateway.enabled); no token is minted and /sindri/gateway/mcp answers this.</summary>
    public static readonly ErrorDefinition GatewayOff = new("SND-GATEWAY-001", ErrorKind.Unavailable, "The gateway is off");

    /// <summary>SND-GATEWAY-002: the directory is not inside a profiled repo, so no token can be scoped to it.</summary>
    public static readonly ErrorDefinition GatewayNoRepo = new("SND-GATEWAY-002", ErrorKind.NotFound, "No profiled repo holds that directory");

    /// <summary>SND-GATEWAY-003: /sindri/gateway/mcp got no bearer token, an unknown one or an expired one (HTTP 401).</summary>
    public static readonly ErrorDefinition GatewayUnauthorized = new("SND-GATEWAY-003", ErrorKind.Forbidden, "The gateway token is missing, unknown or expired");

    /// <summary>SND-GATEWAY-004: a call through /sindri/gateway/mcp named a repo other than the one its token is scoped to (HTTP 200 with an MCP tool error).</summary>
    public static readonly ErrorDefinition GatewayRepoMismatch = new("SND-GATEWAY-004", ErrorKind.Forbidden, "The call names a repo other than the token's");
}
