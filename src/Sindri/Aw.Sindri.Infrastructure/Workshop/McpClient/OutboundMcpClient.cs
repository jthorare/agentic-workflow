using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.McpClient;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Bounded stdio and Streamable HTTP outbound MCP client enforcing pre-spawn server approval and SHA-256 tool schema digest pinning.</summary>
internal sealed partial class OutboundMcpClient : IOutboundMcpClient, IDisposable
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private const int MaxToolPages = 16;

    private readonly IMcpServerApprovalStore _approvals;
    private readonly OutboundMcpHttpTransport _http;

    internal OutboundMcpClient(IMcpServerApprovalStore approvals, HttpClient? httpClient = null)
    {
        _approvals = approvals;
        _http = new OutboundMcpHttpTransport(httpClient);
    }

    public async ValueTask<Result<(IReadOnlyList<McpToolDefinition> Tools, string? SessionHeader)>> ListTools(
        DiscoveredMcpServer server,
        string? authHeader,
        CancellationToken cancellationToken)
    {
        var approved = await VerifyApprovedAsync(server, cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        return server.Transport == McpTransportKind.Http
            ? await ListHttpToolsAsync(server, new OutboundMcpCallRequest(string.Empty, "{}", SessionHeader: null, authHeader, DefaultTimeout), cancellationToken).ConfigureAwait(false)
            : await ListStdioToolsAsync(server, DefaultTimeout, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<OutboundMcpCallResult>> CallPinnedTool(
        DiscoveredMcpServer server,
        OutboundMcpCallRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await VerifyApprovedAsync(server, cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var normalizedArgs = string.IsNullOrWhiteSpace(request.ArgumentsJson) ? "{}" : request.ArgumentsJson;
        if (!IsJsonObject(normalizedArgs))
        {
            return SindriErrors.WorkshopInvalidArgument.With("MCP tool call arguments must be a valid JSON object");
        }

        var normalized = request with { ArgumentsJson = normalizedArgs };
        return server.Transport == McpTransportKind.Http
            ? await CallHttpPinnedAsync(server, approved.Value, normalized, cancellationToken).ConfigureAwait(false)
            : await CallStdioPinnedAsync(server, approved.Value, normalized, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _http.Dispose();

    private async ValueTask<Result<McpServerApproval>> VerifyApprovedAsync(DiscoveredMcpServer server, CancellationToken cancellationToken)
    {
        var stored = await _approvals.Get(server.Name, cancellationToken).ConfigureAwait(false);
        return stored.IsError ? stored.Error : OutboundMcpPolicy.VerifyServerApproved(server, stored.Value);
    }

    private async ValueTask<Result<(IReadOnlyList<McpToolDefinition> Tools, string? SessionHeader)>> ListHttpToolsAsync(
        DiscoveredMcpServer server,
        OutboundMcpCallRequest context,
        CancellationToken cancellationToken)
    {
        var timeout = context.Timeout ?? DefaultTimeout;
        var session = context.SessionHeader;
        if (string.IsNullOrEmpty(session))
        {
            var initParams = $"{{\"protocolVersion\":\"{OutboundMcpHttpTransport.ProtocolVersion}\",\"capabilities\":{{}},\"clientInfo\":{{\"name\":\"sindri\",\"version\":\"1\"}}}}";
            var init = await _http.RpcAsync(new HttpRpcCall(server.Url, 1, "initialize", initParams, session, context.AuthHeader, timeout), cancellationToken).ConfigureAwait(false);
            if (init.IsError)
            {
                return init.Error;
            }

            session = init.Value.SessionHeader;
        }

        return await CollectToolsAsync(
            (page, cursor, ct) => HttpListPageAsync(server.Url, page, cursor, context with { SessionHeader = session }, ct),
            next => session = next,
            () => session,
            cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(JsonElement Payload, string? Session)>> HttpListPageAsync(
        string url,
        int page,
        string cursor,
        OutboundMcpCallRequest context,
        CancellationToken cancellationToken)
    {
        var paramsJson = cursor.Length == 0 ? "{}" : $"{{\"cursor\":\"{JsonEncodedText.Encode(cursor)}\"}}";
        var call = new HttpRpcCall(url, 10 + page, "tools/list", paramsJson, context.SessionHeader, context.AuthHeader, context.Timeout ?? DefaultTimeout);
        var reply = await _http.RpcAsync(call, cancellationToken).ConfigureAwait(false);
        return reply.IsError ? reply.Error : (reply.Value.Result, reply.Value.SessionHeader);
    }

    private static async ValueTask<Result<(IReadOnlyList<McpToolDefinition> Tools, string? SessionHeader)>> ListStdioToolsAsync(
        DiscoveredMcpServer server,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var opened = await OutboundMcpStdioTransport.OpenAsync(server, timeout, cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return opened.Error;
        }

        using var transport = opened.Value;
        return await CollectStdioToolsAsync(transport, timeout, cancellationToken).ConfigureAwait(false);
    }

    private static ValueTask<Result<(IReadOnlyList<McpToolDefinition> Tools, string? SessionHeader)>> CollectStdioToolsAsync(
        OutboundMcpStdioTransport transport,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        CollectToolsAsync(
            async (page, cursor, ct) =>
            {
                var paramsJson = cursor.Length == 0 ? "{}" : $"{{\"cursor\":\"{JsonEncodedText.Encode(cursor)}\"}}";
                var reply = await transport.RpcAsync(10 + page, "tools/list", paramsJson, timeout, ct).ConfigureAwait(false);
                return reply.IsError ? reply.Error : (reply.Value, null);
            },
            static _ => { },
            static () => null,
            cancellationToken);

    private static async ValueTask<Result<(IReadOnlyList<McpToolDefinition> Tools, string? SessionHeader)>> CollectToolsAsync(
        Func<int, string, CancellationToken, ValueTask<Result<(JsonElement Payload, string? Session)>>> fetchPage,
        Action<string?> onSession,
        Func<string?> currentSession,
        CancellationToken cancellationToken)
    {
        var tools = new List<McpToolDefinition>();
        var cursor = string.Empty;
        for (var page = 0; page < MaxToolPages; page++)
        {
            var reply = await fetchPage(page, cursor, cancellationToken).ConfigureAwait(false);
            if (reply.IsError)
            {
                return reply.Error;
            }

            onSession(reply.Value.Session);
            ParseToolsPage(reply.Value.Payload, tools);
            cursor = reply.Value.Payload.TryGetProperty("nextCursor", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() ?? string.Empty : string.Empty;
            if (cursor.Length == 0)
            {
                break;
            }
        }

        return (tools, currentSession());
    }

    private async ValueTask<Result<OutboundMcpCallResult>> CallHttpPinnedAsync(
        DiscoveredMcpServer server,
        McpServerApproval approval,
        OutboundMcpCallRequest request,
        CancellationToken cancellationToken)
    {
        var listed = await ListHttpToolsAsync(server, request, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var check = VerifyLiveTool(listed.Value.Tools, request.ToolName, approval);
        if (check.IsError)
        {
            return check.Error;
        }

        var callParams = $"{{\"name\":\"{JsonEncodedText.Encode(request.ToolName)}\",\"arguments\":{request.ArgumentsJson}}}";
        var rpc = new HttpRpcCall(server.Url, 100, "tools/call", callParams, listed.Value.SessionHeader, request.AuthHeader, request.Timeout ?? DefaultTimeout);
        var reply = await _http.RpcAsync(rpc, cancellationToken).ConfigureAwait(false);
        return reply.IsError ? reply.Error : ParseCallResult(request.ToolName, reply.Value.Result, reply.Value.SessionHeader);
    }

    private static async ValueTask<Result<OutboundMcpCallResult>> CallStdioPinnedAsync(
        DiscoveredMcpServer server,
        McpServerApproval approval,
        OutboundMcpCallRequest request,
        CancellationToken cancellationToken)
    {
        var timeout = request.Timeout ?? DefaultTimeout;
        var opened = await OutboundMcpStdioTransport.OpenAsync(server, timeout, cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return opened.Error;
        }

        using var transport = opened.Value;
        var listed = await CollectStdioToolsAsync(transport, timeout, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var check = VerifyLiveTool(listed.Value.Tools, request.ToolName, approval);
        if (check.IsError)
        {
            return check.Error;
        }

        var callParams = $"{{\"name\":\"{JsonEncodedText.Encode(request.ToolName)}\",\"arguments\":{request.ArgumentsJson}}}";
        var reply = await transport.RpcAsync(100, "tools/call", callParams, timeout, cancellationToken).ConfigureAwait(false);
        return reply.IsError ? reply.Error : ParseCallResult(request.ToolName, reply.Value, sessionHeader: null);
    }

    private static Result<McpPinnedTool> VerifyLiveTool(IReadOnlyList<McpToolDefinition> liveTools, string toolName, McpServerApproval approval)
    {
        var live = liveTools.FirstOrDefault(t => string.Equals(t.Name, toolName, StringComparison.Ordinal));
        return live is null
            ? SindriErrors.WorkshopNotFound.With($"MCP tool '{toolName}' was not listed by '{approval.ServerName}'")
            : OutboundMcpPolicy.VerifyToolPinned(live, approval);
    }
}
