using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.McpClient;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Bounded stdio JSON-RPC session for one approved outbound MCP server (drains stderr, enforces inline stdout byte cap, and kills children on init failure).</summary>
internal sealed class OutboundMcpStdioTransport : IDisposable
{
    private const int MaxLinesPerRpc = 32;
    internal const int MaxLineBytes = 1_048_576;

    private readonly Process _process;
    private readonly CancellationTokenSource _stderrStop = new();
    private readonly Task _stderrDrain;

    private OutboundMcpStdioTransport(Process process)
    {
        _process = process;
        _stderrDrain = DrainStderrAsync(process.StandardError.BaseStream, _stderrStop.Token);
    }

    internal static async ValueTask<Result<OutboundMcpStdioTransport>> OpenAsync(DiscoveredMcpServer server, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var startInfo = ChildEnvironment.Start(server.Command, server.Args);
        startInfo.RedirectStandardInput = true;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;
        startInfo.CreateNoWindow = true;

        OutboundMcpStdioTransport? transport = null;
        try
        {
            var process = Process.Start(startInfo);
            if (process is null)
            {
                return SindriErrors.WorkshopMcpCallFailed.With($"failed to spawn MCP server '{server.Name}'");
            }

            transport = new OutboundMcpStdioTransport(process);
            var init = await transport.InitializeAsync(timeout, cancellationToken).ConfigureAwait(false);
            if (init.IsError)
            {
                transport.Dispose();
                return init.Error;
            }

            var opened = transport;
            transport = null;
            return opened;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            transport?.Dispose();
            return SindriErrors.WorkshopMcpCallFailed.With($"failed to start MCP server '{server.Name}': {e.Message}");
        }
        catch
        {
            transport?.Dispose();
            throw;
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

        _stderrStop.Cancel();
        _ = _stderrDrain.IsCompleted;
        _process.Dispose();
        _stderrStop.Dispose();
    }

    private async ValueTask<Result<Unit>> InitializeAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var initParams = $"{{\"protocolVersion\":\"{OutboundMcpHttpTransport.ProtocolVersion}\",\"capabilities\":{{}},\"clientInfo\":{{\"name\":\"sindri\",\"version\":\"1\"}}}}";
        var reply = await RpcAsync(1, "initialize", initParams, timeout, cancellationToken).ConfigureAwait(false);
        if (reply.IsError)
        {
            return reply.Error;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            await _process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}".AsMemory(), cts.Token).ConfigureAwait(false);
            await _process.StandardInput.FlushAsync(cts.Token).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SindriErrors.WorkshopMcpCallFailed.With("MCP stdio notifications/initialized timed out");
        }
    }

    private async ValueTask<Result<JsonElement>> ReadReplyAsync(long expectedId, string method, CancellationToken cancellationToken)
    {
        var stdout = _process.StandardOutput.BaseStream;
        for (var i = 0; i < MaxLinesPerRpc; i++)
        {
            var lineResult = await ReadBoundedLineAsync(stdout, method, cancellationToken).ConfigureAwait(false);
            if (lineResult.IsError)
            {
                return lineResult.Error;
            }

            if (TryMatchReply(lineResult.Value, expectedId, method, out var result))
            {
                return result;
            }
        }

        return SindriErrors.WorkshopMcpCallFailed.With($"no matching JSON-RPC response for '{method}'");
    }

    internal static async ValueTask<Result<string>> ReadBoundedLineAsync(Stream stream, string method, CancellationToken cancellationToken)
    {
        using var line = new MemoryStream();
        var single = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(single.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return line.Length > 0
                    ? Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length)
                    : SindriErrors.WorkshopMcpCallFailed.With($"MCP stdio server closed output while waiting for '{method}'");
            }

            if (single[0] == (byte)'\n')
            {
                return TrimTrailingCarriageReturn(line);
            }

            if (line.Length >= MaxLineBytes)
            {
                return SindriErrors.WorkshopMcpCallFailed.With($"MCP stdio response for '{method}' exceeded byte cap");
            }

            line.WriteByte(single[0]);
        }
    }

    private static string TrimTrailingCarriageReturn(MemoryStream line)
    {
        var len = (int)line.Length;
        var buf = line.GetBuffer();
        if (len > 0 && buf[len - 1] == (byte)'\r')
        {
            len--;
        }

        return Encoding.UTF8.GetString(buf, 0, len);
    }

    private static async Task DrainStderrAsync(Stream stderr, CancellationToken cancellationToken)
    {
        var discard = new byte[4096];
        try
        {
            while (await stderr.ReadAsync(discard, cancellationToken).ConfigureAwait(false) > 0)
            {
                // discard bounded stderr chunks to prevent pipe buffer deadlocks
            }
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // stream closed on shutdown
        }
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
