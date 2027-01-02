using Aw.Sindri.Contracts.Routes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Sindri.Core;

namespace Aw.Sindri.Cli.Mcp;

// The JSON-RPC frame helpers of the gateway bridge: reading a reply out of a POST body, the error frame, the catalog hash.
internal sealed partial class McpGatewayBridge
{
    private static readonly System.Text.Json.JsonDocumentOptions _inputOptions = new() { AllowDuplicateProperties = false };

    private async Task Write(string frame, CancellationToken cancellationToken)
    {
        await _write.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _out!.WriteAsync((frame + "\n").AsMemory(), cancellationToken).ConfigureAwait(false);   // why: Run sets the writer before any message is read
            await _out.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _write.Release();
        }
    }

    // The JSON-RPC reply in a POST body: plain JSON, or an event stream whose last 'data:' frame names the id.
    private static JsonObject ReplyOf(string body, JsonNode? id)
    {
        foreach (var candidate in Candidates(body))
        {
            try
            {
                if (JsonNode.Parse(candidate) is JsonObject reply && JsonNode.DeepEquals(reply["jsonrpc"], "2.0")
                    && reply["id"] is not null && (id is null || JsonNode.DeepEquals(reply["id"], id))
                    && (reply.ContainsKey("result") != (reply["error"] is JsonObject)))
                {
                    return reply;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // not a frame: try the next
            }
        }

        return ErrorFrame(id, -32603, $"{SindriErrors.GatewayBadReply.Code}: Sindri's answer was not a JSON-RPC reply");
    }

    private static List<string> Candidates(string body)
    {
        var data = body.Split('\n').Select(static l => l.TrimEnd('\r')).Where(static l => l.StartsWith("data:", StringComparison.Ordinal)).Select(static l => l[5..].TrimStart()).Reverse().ToList();
        return data.Count > 0 ? data : [body];
    }

    // Let long polls return their normal timedOut result before the gateway gives up. Leave
    // out-of-range values untouched so the tool still reports invalid arguments.
    private string BoundWait(JsonObject frame, string original)
    {
        if (frame["params"] is not JsonObject parameters || parameters["name"] is not JsonValue name
            || !name.TryGetValue<string>(out var tool)
            || WaitArgument(tool) is not { } wait
            || parameters["arguments"] is not JsonObject arguments)
        {
            return original;
        }

        var limit = Math.Max(1, (int)options.CallDeadline.TotalSeconds - 5);
        if (arguments[wait.Key] is { } value && !IsLongWait(value, limit, wait.Maximum))
        {
            return original;
        }

        arguments[wait.Key] = limit;
        return frame.ToJsonString();
    }

    private static (string Key, int Maximum)? WaitArgument(string? tool) => tool switch
    {
        McpToolNames.WorkflowCall => ("waitSeconds", McpToolNames.WorkflowCallMaxWaitSeconds),
        McpToolNames.PrWait or McpToolNames.WorkflowWait or McpToolNames.MateAsk => ("timeoutSeconds", 600),
        _ => null,
    };

    private static bool IsLongWait(JsonNode value, int limit, int maximum) =>
        value is JsonValue timeout && timeout.TryGetValue<int>(out var seconds) && seconds > limit && seconds <= maximum;

    private static void AdvertiseListChanged(JsonObject reply)
    {
        if (reply["result"] is JsonObject result)
        {
            var capabilities = result["capabilities"] as JsonObject ?? [];
            var tools = capabilities["tools"] as JsonObject ?? [];
            tools["listChanged"] = true;
            capabilities["tools"] = tools;
            result["capabilities"] = capabilities;
        }
    }

    private static JsonObject ErrorFrame(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    private static string HashOf(JsonObject reply) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reply["result"]?.ToJsonString() ?? string.Empty)));
}
