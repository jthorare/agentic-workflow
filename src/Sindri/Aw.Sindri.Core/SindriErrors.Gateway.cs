using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-GW-002: the MCP stdio gateway got no answer from Sindri within its call deadline (Executor MCP layer, PR 3). A JSON-RPC error -32001 on the client's stdout.</summary>
    public static readonly ErrorDefinition GatewayUnreachable = new("SND-GW-002", ErrorKind.Unavailable, "Sindri did not answer the MCP gateway in time (fix: sindri status; the gateway reconnects on its own once Sindri is back)");

    /// <summary>SND-GW-001: a line on the MCP stdio gateway's input was not a JSON-RPC request (not JSON, or a method that is not a string). A JSON-RPC error on the client's stdout.</summary>
    public static readonly ErrorDefinition GatewayBadFrame = new("SND-GW-001", ErrorKind.Invalid, "The MCP gateway got a line that is not a JSON-RPC request (fix: send one JSON-RPC message per line)");

    /// <summary>SND-GW-003: Sindri answered the MCP stdio gateway with a body that is not a JSON-RPC reply. A JSON-RPC error -32603 on the client's stdout.</summary>
    public static readonly ErrorDefinition GatewayBadReply = new("SND-GW-003", ErrorKind.Unavailable, "Sindri's answer to the MCP gateway was not a JSON-RPC reply (fix: sindri doctor; check that the repo header names a profiled repo)");

    /// <summary>SND-GATEWAY-001: the gateway endpoint is off (profile key harness.gateway.enabled); no token is minted and /sindri/gateway/mcp answers this.</summary>
    public static readonly ErrorDefinition GatewayOff = new("SND-GATEWAY-001", ErrorKind.Unavailable, "The gateway is off");

    /// <summary>SND-GATEWAY-002: the directory is not inside a profiled repo, so no token can be scoped to it.</summary>
    public static readonly ErrorDefinition GatewayNoRepo = new("SND-GATEWAY-002", ErrorKind.NotFound, "No profiled repo holds that directory");

    /// <summary>SND-GATEWAY-003: /sindri/gateway/mcp got no bearer token, an unknown one or an expired one (HTTP 401).</summary>
    public static readonly ErrorDefinition GatewayUnauthorized = new("SND-GATEWAY-003", ErrorKind.Forbidden, "The gateway token is missing, unknown or expired");

    /// <summary>SND-GATEWAY-004: a call through /sindri/gateway/mcp named a repo other than the one its token is scoped to (HTTP 200 with an MCP tool error).</summary>
    public static readonly ErrorDefinition GatewayRepoMismatch = new("SND-GATEWAY-004", ErrorKind.Forbidden, "The call names a repo other than the token's");
}
