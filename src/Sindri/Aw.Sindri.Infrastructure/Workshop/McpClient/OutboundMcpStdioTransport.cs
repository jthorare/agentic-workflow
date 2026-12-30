using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.McpClient;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Bounded stdio JSON-RPC session for one approved outbound MCP server.</summary>
internal sealed class OutboundMcpStdioTransport : IDisposable
{
    private const int MaxLinesPerRpc = 32;
    private const int MaxLineBytes = 1_048_576;

    private readonly Process _process;

    private OutboundMcpStdioTransport(Process process)
    {
        _process = process;
    }

    internal static async ValueTask<Result<OutboundMcpStdioTransport>> OpenAsync(DiscoveredMcpServer server, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var startInfo = ChildEnvironment.Start(server.Command, server.Args);
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.CreateNoWindow = true;

        try
        {
            var process = Process.Start(startInfo);
            if (process is null)
            {
                return SindriErrors.WorkshopMcpCallFailed.With($"failed to spawn MCP server '{server.Name}'");
            }

            var transport = new OutboundMcpStdioTransport(process);
            var init = await transport.InitializeAsync(timeout, cancellationToken).ConfigureAwait(false);
            if (init.IsError)
            {
                transport.Dispose();
                return init.Error;
            }

            return transport;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return SindriErrors.WorkshopMcpCallFailed.With($"failed to start MCP server '{server.Name}': {e.Message}");
        }
    }

    internal async ValueTask<Result<JsonElement>> RpcAsync(long rpcId, string method, string paramsJson, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        var idText = rpcId.ToString(CultureInfo.InvariantCulture);
        var line = $"{{\"jsonrpc\":\"2.0\",\"id\":{idText},\"method\":\"{JsonEncodedText.Encode(method)}\",\"params\":{paramsJson}}}";
        try
        {
            await _process.StandardInput.WriteLineAsync(line.AsMemory(), cts.Token).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync(cts.Token).ConfigureAwait(false);
            return await ReadReplyAsync(rpcId, method, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.WorkshopMcpCallFailed.With($"MCP stdio call '{method}' timed out");
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
        {
            return SindriErrors.WorkshopMcpCallFailed.With($"MCP stdio call '{method}' failed: {e.Message}");
        }
    }

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // process already exited
        }

        _process.Dispose();
    }

    private async ValueTask<Result<Unit>> InitializeAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var initParams = $"{{\"protocolVersion\":\"{OutboundMcpHttpTransport.ProtocolVersion}\",\"capabilities\":{{}},\"clientInfo\":{{\"name\":\"sindri\",\"version\":\"1\"}}}}";
        var reply = await RpcAsync(1, "initialize", initParams, timeout, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        await _process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}".AsMemory(), cancellationToken).ConfigureAwait(false);
        await _process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
        return Unit.Value;
    }

    private async ValueTask<Result<JsonElement>> ReadReplyAsync(long expectedId, string method, CancellationToken cancellationToken)
    {
        for (var i = 0; i < MaxLinesPerRpc; i++)
        {
            var raw = await _process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (raw is null)
            {
                return SindriErrors.WorkshopMcpCallFailed.With($"MCP stdio server closed output while waiting for '{method}'");
            }

            if (Encoding.UTF8.GetByteCount(raw) > MaxLineBytes)
            {
                return SindriErrors.WorkshopMcpCallFailed.With($"MCP stdio response for '{method}' exceeded byte cap");
            }

            if (TryMatchReply(raw, expectedId, method, out var result))
            {
                return result;
            }
        }

        return SindriErrors.WorkshopMcpCallFailed.With($"no matching JSON-RPC response for '{method}'");
    }

    private static bool TryMatchReply(string raw, long expectedId, string method, out Result<JsonElement> matched)
    {
        matched = default!;   // why: only read when returning true
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number || !idEl.TryGetInt64(out var got) || got != expectedId)
            {
                return false;
            }

            if (doc.RootElement.TryGetProperty("error", out var errEl))
            {
                var msg = errEl.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : "MCP RPC error";
                matched = SindriErrors.WorkshopMcpCallFailed.With($"MCP RPC error on '{method}': {msg}");
                return true;
            }

            matched = doc.RootElement.TryGetProperty("result", out var resEl)
                ? resEl.Clone()
                : SindriErrors.WorkshopMcpCallFailed.With($"missing JSON-RPC result on '{method}'");
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
