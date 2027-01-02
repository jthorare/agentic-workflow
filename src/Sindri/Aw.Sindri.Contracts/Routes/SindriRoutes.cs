namespace Aw.Sindri.Contracts.Routes;

/// <summary>The paths of Sindri's HTTP API that more than one program names.</summary>
public static partial class SindriRoutes
{
    /// <summary>The name the remote port gives itself in the answer of <see cref="AppReady"/>.</summary>
    public const string RemoteService = "sindri-remote";

    /// <summary>GET: what answers on the remote port, open to all.</summary>
    public const string AppReady = "/app/ready";

    /// <summary>POST: a pair code for a device's credential.</summary>
    public const string AppPair = "/app/pair";

    /// <summary>GET: the process id and the start epoch.</summary>
    public const string Ping = "/sindri/ping";

    /// <summary>The MCP endpoint.</summary>
    public const string Mcp = "/sindri/mcp";

    /// <summary>GET: says when the MCP tool list changed.</summary>
    public const string McpCatalogStream = Mcp + "/catalog-stream";
}
