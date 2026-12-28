using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Executor.Host;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Environment.SetEnvironmentVariable("AW_EXECUTOR_TOKEN", value: null);
        if (args is not [var channel])
        {
            await Console.Error.WriteLineAsync("usage: aw-executor-stdio <broker.socket>").ConfigureAwait(false);
            return 2;
        }

        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            using var startup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(channel), startup.Token).ConfigureAwait(false);
            await using var stream = new NetworkStream(socket);
            using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            // The broker binds the session to the repo of the directory the provider started this worker in.
            var directory = Convert.ToBase64String(Encoding.UTF8.GetBytes(Directory.GetCurrentDirectory()));
            await stream.WriteAsync(Encoding.ASCII.GetBytes("OPEN 1 " + directory + "\n"), startup.Token).ConfigureAwait(false);
            var opened = await reader.ReadLineAsync(startup.Token).ConfigureAwait(false);
            if (opened is null || !opened.StartsWith("CA ", StringComparison.Ordinal))
            {
                throw new AuthenticationException();
            }

            // The authority comes from the same channel that issues the grant. A
            // provider cannot redirect a real broker grant by substituting a CA path.
            using var anchor = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(opened[3..]));
            var transport = new ExecutorTransport(anchor, stream, reader);
            while (await Console.In.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
            {
                await Dispatch(transport, line).ConfigureAwait(false);
            }

            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or SocketException or IOException or AuthenticationException or CryptographicException or FormatException or OperationCanceledException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync("Executor session unavailable. Check installation and relaunch the provider.").ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task Dispatch(ExecutorTransport transport, string line)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(line, documentOptions: ExecutorTransport.StrictJson);
        }
        catch (JsonException)
        {
            await Error(id: null, -32700, "Invalid JSON").ConfigureAwait(false);
            return;
        }

        if (node is not JsonObject frame || frame["method"] is not JsonValue method || !method.TryGetValue<string>(out _))
        {
            return;
        }

        var id = frame["id"]?.DeepClone();
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var response = await transport.Post(line, deadline.Token).ConfigureAwait(false);
            if (id is not null)
            {
                if (JsonNode.Parse(response, documentOptions: ExecutorTransport.StrictJson) is not JsonObject reply || !JsonNode.DeepEquals(reply["id"], id))
                {
                    throw new IOException();
                }

                await Console.Out.WriteLineAsync(reply.ToJsonString()).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or HttpRequestException or AuthenticationException or OperationCanceledException or JsonException or FormatException or ArgumentException or InvalidOperationException)
        {
            if (id is not null)
            {
                await Error(id, -32001, "Executor unavailable. Check sign-in and relaunch.").ConfigureAwait(false);
            }
        }
    }

    private static Task Error(JsonNode? id, int code, string message) =>
        Console.Out.WriteLineAsync(new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = id,
            ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
        }.ToJsonString());
}
