using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>SND-GW-002: the MCP stdio gateway got no answer from Sindri within its call deadline (Executor MCP layer, PR 3). A JSON-RPC error -32001 on the client's stdout.</summary>
    public static readonly ErrorDefinition GatewayUnreachable = new("SND-GW-002", ErrorKind.Unavailable, "Sindri did not answer the MCP gateway in time (fix: sindri status; the gateway reconnects on its own once Sindri is back)");
}
