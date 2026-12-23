using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Host.Mcp;

namespace Aw.Sindri.Host.Executor;

/// <summary>
/// The three tools of the Executor listener, 'search', 'describe' and 'call', over the tools of /sindri/mcp. Every upstream request
/// carries the repo of the session's bearer and asks for the full catalog; a 'repo' argument naming another repo is refused here.
/// Stateless: one JSON-RPC message in, one reply out.
/// </summary>
/// <param name="upstream">The client that reaches the control plane.</param>
/// <param name="controlPort">The control plane's port.</param>
internal sealed class ExecutorMcp(HttpClient upstream, int controlPort)
{
    private const string Search = "search";
    private const string Describe = "describe";
    private const string CallTool = "call";

    // why: read here, not from the MCP endpoint's property, so this folder doesn't depend on Host.Mcp at run time (ARCH-CYCLE-001)
    private static string Build { get; } =
        typeof(ExecutorMcp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <summary>The reply to <paramref name="frame"/> for a session bound to <paramref name="repo"/>; null for a notification.</summary>
    internal async Task<JsonObject?> Handle(JsonObject frame, string repo, CancellationToken cancellationToken)
    {
        if (frame["id"] is not { } id || frame["method"] is not JsonValue value || !value.TryGetValue<string>(out var method))
        {
            return null;
        }

        var parameters = frame["params"] as JsonObject;
        try
        {
            return method switch
            {
                "initialize" => Result(id, Initialize(parameters)),
                "ping" => Result(id, []),
                "tools/list" => Result(id, new JsonObject { ["tools"] = Tools() }),
                "tools/call" => await Call(id, parameters, repo, cancellationToken).ConfigureAwait(false),
                _ => Error(id, -32601, "the Executor listener has no method " + method),
            };
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or InvalidOperationException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return Error(id, -32001, "Sindri did not answer");
        }
    }

    internal static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };

    private static JsonObject Initialize(JsonObject? parameters) => new()
    {
        ["protocolVersion"] = Text(parameters, "protocolVersion") ?? "2025-06-18",
        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
        ["serverInfo"] = new JsonObject { ["name"] = "executor", ["version"] = Build },
    };

    private static JsonArray Tools() => new(
        Tool(Search, "Find Sindri tools by words in their name or description.", "query", required: false),
        Tool(Describe, "The input schema of one Sindri tool.", "name", required: true),
        Tool(CallTool, "Call one Sindri tool by name, with its arguments as an object.", "name", required: true, withArguments: true));

    private static JsonObject Tool(string name, string description, string argument, bool required, bool withArguments = false)
    {
        var properties = new JsonObject { [argument] = new JsonObject { ["type"] = "string" } };
        if (withArguments)
        {
            properties["arguments"] = new JsonObject { ["type"] = "object" };
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required)
        {
            schema["required"] = new JsonArray(JsonValue.Create(argument));
        }

        return new JsonObject { ["name"] = name, ["description"] = description, ["inputSchema"] = schema };
    }

    private async Task<JsonObject> Call(JsonNode id, JsonObject? parameters, string repo, CancellationToken cancellationToken)
    {
        var arguments = parameters?["arguments"] as JsonObject;
        var name = Text(arguments, "name");
        switch (Text(parameters, "name"))
        {
            case Search:
                return Result(id, Answer(Matches(await Catalog(repo, cancellationToken).ConfigureAwait(false), Text(arguments, "query"))));
            case Describe:
                var tools = await Catalog(repo, cancellationToken).ConfigureAwait(false);
                var found = tools.OfType<JsonObject>().FirstOrDefault(t => string.Equals(Text(t, "name"), name, StringComparison.Ordinal));
                return Result(id, found is null ? Refusal("no Sindri tool has that name (fix: use search)") : Answer(found));
            case CallTool when name is { Length: > 0 }:
                return await Forward(id, name, arguments?["arguments"] as JsonObject, repo, cancellationToken).ConfigureAwait(false);
            default:
                return Error(id, -32602, "name one of search, describe or call, and for call the Sindri tool's name");
        }
    }

    private async Task<JsonObject> Forward(JsonNode id, string name, JsonObject? arguments, string repo, CancellationToken cancellationToken)
    {
        if (Text(arguments, "repo") is { } named && !Names(named, repo))
        {
            return Result(id, Refusal(string.Create(CultureInfo.InvariantCulture, $"this session is bound to '{repo}', the call names '{named}' (fix: open a session in that repo's checkout)")));
        }

        var call = new JsonObject { ["name"] = name, ["arguments"] = arguments?.DeepClone() ?? new JsonObject() };
        var reply = await Post(Request("tools/call", call), repo, cancellationToken).ConfigureAwait(false);
        reply["id"] = id.DeepClone();
        return reply;
    }

    private static bool Names(string named, string repo) =>
        string.Equals(named, repo, StringComparison.OrdinalIgnoreCase) || named.EndsWith("/" + repo, StringComparison.OrdinalIgnoreCase);

    private static JsonArray Matches(JsonArray tools, string? query)
    {
        var words = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new JsonArray([.. tools.OfType<JsonObject>()
            .Where(tool => words.All(word => (Text(tool, "name") + " " + Text(tool, "description")).Contains(word, StringComparison.OrdinalIgnoreCase)))
            .Select(static tool => (JsonNode)new JsonObject { ["name"] = Text(tool, "name"), ["description"] = Text(tool, "description") })]);
    }

    private async Task<JsonArray> Catalog(string repo, CancellationToken cancellationToken)
    {
        var reply = await Post(Request("tools/list", []), repo, cancellationToken).ConfigureAwait(false);
        return reply["result"]?["tools"] as JsonArray ?? throw new JsonException();
    }

    private static JsonObject Request(string method, JsonObject parameters) =>
        new() { ["jsonrpc"] = "2.0", ["id"] = 1, ["method"] = method, ["params"] = parameters };

    // One POST, never retried: a tools/call may have run even when the answer is lost.
    private async Task<JsonObject> Post(JsonObject frame, string repo, CancellationToken cancellationToken)
    {
        var uri = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{controlPort}{McpEndpoint.Path}"));
        using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(frame.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.Add(SindriHeaders.Repo, repo);
        request.Headers.Add(McpToolTable.CatalogHeader, "full");
        using var response = await upstream.SendAsync(request, cancellationToken).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var data = body.Split('\n').Select(static l => l.TrimEnd('\r')).Where(static l => l.StartsWith("data:", StringComparison.Ordinal)).Select(static l => l[5..]).ToList();
        foreach (var candidate in data.Count > 0 ? data : [body])
        {
            if (JsonNode.Parse(candidate) is JsonObject reply && (reply.ContainsKey("result") || reply.ContainsKey("error")))
            {
                return reply;
            }
        }

        throw new JsonException();
    }

    private static string? Text(JsonObject? source, string name) =>
        source?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static JsonObject Answer(JsonNode content) => Content(content.ToJsonString(), failed: false);

    private static JsonObject Refusal(string message) => Content(message, failed: true);

    private static JsonObject Content(string text, bool failed) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        ["isError"] = failed,
    };

    private static JsonObject Result(JsonNode id, JsonObject result) => new() { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone(), ["result"] = result };
}
