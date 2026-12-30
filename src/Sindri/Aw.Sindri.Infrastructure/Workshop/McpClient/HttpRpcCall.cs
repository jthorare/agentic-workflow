namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Parameters for one outbound Streamable HTTP JSON-RPC call.</summary>
internal sealed record HttpRpcCall(
    string Url,
    long RpcId,
    string Method,
    string ParamsJson,
    string? SessionHeader,
    string? AuthHeader,
    TimeSpan Timeout);
