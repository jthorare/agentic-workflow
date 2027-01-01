using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// A Rex server's control socket (`rex.control.v1`) as Rex 1.0.1 answers it, recorded on 2026-12-28: a hello and a welcome, then one JSON response for each request. It holds one
/// block whose screen the test sets; typed text is added to it.
/// </summary>
internal sealed class FakeRexServer : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly CancellationTokenSource _over = new();
    private readonly ConcurrentQueue<string> _heard = new();
    private byte[] _long = [];

    private FakeRexServer(WebApplication app)
    {
        _app = app;
    }

    public string Protocol { get; set; } = "rex.control.v1";

    public string Screen { get; set; } = "claude> ";

    /// <summary>The method answered with an error.</summary>
    public string? Refuses { get; set; }

    /// <summary>The method that ends the connection without an answer.</summary>
    public string? Drops { get; set; }

    /// <summary>The method that gets no answer.</summary>
    public string? Ignores { get; set; }

    /// <summary>The method answered without a payload.</summary>
    public string? AnswersBare { get; set; }

    /// <summary>What was attached, typed, pressed, pasted and turned, in order.</summary>
    public string[] Heard => [.. _heard];

    public static async Task<FakeRexServer> Start(string path, CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        _ = builder.Logging.ClearProviders();
        _ = builder.WebHost.ConfigureKestrel(kestrel => kestrel.ListenUnixSocket(path));
        var app = builder.Build();
        var server = new FakeRexServer(app);
        _ = app.UseWebSockets();
        _ = app.Map("/api/control", server.Serve);
        await app.StartAsync(cancellationToken);
        return server;
    }

    public async ValueTask DisposeAsync()
    {
        await _over.CancelAsync();
        await _app.DisposeAsync();
    }

    private async Task Serve(HttpContext context)
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync("rex.control.v1");
        try
        {
            _ = await Read(socket);
            await Send(socket, new JsonObject { ["type"] = "welcome", ["protocol"] = Protocol });
            while (await Read(socket) is { } request)
            {
                var payload = request["payload"]!;
                var method = (string)request["method"]!;
                var name = method == "block.method" ? (string)payload["method"]! : method;
                if (name == Drops)
                {
                    context.Abort();
                    return;
                }

                if (name == Ignores)
                {
                    continue;
                }

                var answer = new JsonObject { ["type"] = "response", ["id"] = (string)request["id"]! };
                var refused = name == Refuses || !IsForTheBlock(method, payload);
                answer[refused ? "error" : "payload"] = refused ? new JsonObject { ["code"] = "bad_request" } : Answer(name, payload);
                if (name == AnswersBare)
                {
                    _ = answer.Remove("payload");
                }

                await Send(socket, new JsonObject { ["type"] = "event" });   // Rex sends the session's events in between
                await Send(socket, answer);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException)
        {
            // the client went, or the test ended the server
        }
    }

    private static bool IsForTheBlock(string method, JsonNode payload) =>
        (string?)payload["session_id"] == "sess-9" && (method == "session.attach" || (string?)payload["block_id"] == "blk_1");

    private JsonObject Answer(string name, JsonNode payload)
    {
        switch (name)
        {
            case "format":
                return Format((int)payload["args"]!["max_bytes"]!);
            case "blob_read":
                return Part((int)payload["args"]!["offset"]!, (int)payload["args"]!["max_bytes"]!);
            case "size":
                return new JsonObject { ["columns"] = 80, ["rows"] = 24 };
            case "write":
                Screen += (string)payload["args"]!["data"]!;
                _heard.Enqueue("write " + (string)payload["args"]!["data"]!);
                break;
            case "session.attach":
                _heard.Enqueue("attach " + (string)payload["session_id"]!);
                break;
            case "client.key":
                var key = payload["key"]!;
                _heard.Enqueue($"{(string)key["key"]!} {(string)key["mods"]!} {(string)key["action"]!}");
                break;
            case "block.event":
                var turned = payload["event"]!["payload"]!;
                _heard.Enqueue((string)payload["event"]!["type"]! == "paste" ? "paste " + (string)turned["text"]! : $"wheel {turned["delta_y"]} {turned["x"]} {turned["y"]}");
                break;
            default:
                throw new InvalidOperationException(name);
        }

        return [];
    }

    private JsonObject Format(int most)
    {
        var all = Encoding.UTF8.GetBytes(Screen);
        if (all.Length <= most)
        {
            return new JsonObject { ["content"] = Screen, ["total"] = all.Length, ["eof"] = true };
        }

        _long = all;
        return new JsonObject { ["content"] = Encoding.UTF8.GetString(all.AsSpan(0, most)), ["total"] = all.Length, ["id"] = 7 };
    }

    private JsonObject Part(int from, int most)
    {
        var end = Math.Min(from + Math.Min(200_000, most), _long.Length);   // shorter than asked for, as Rex may
        while (end < _long.Length && (_long[end] & 0xC0) == 0x80)
        {
            end--;   // Rex never ends a part inside a character, but it starts one there: with U+FFFD
        }

        return new JsonObject { ["data"] = Encoding.UTF8.GetString(_long.AsSpan(from, end - from)), ["eof"] = end == _long.Length };
    }

    private async Task<JsonNode?> Read(WebSocket socket)
    {
        using var message = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var got = await socket.ReceiveAsync(buffer.AsMemory(), _over.Token);
            if (got.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            await message.WriteAsync(buffer.AsMemory(0, got.Count), _over.Token);
            if (got.EndOfMessage)
            {
                return JsonNode.Parse(message.ToArray());
            }
        }
    }

    private async Task Send(WebSocket socket, JsonObject message) => await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, endOfMessage: true, _over.Token);
}
