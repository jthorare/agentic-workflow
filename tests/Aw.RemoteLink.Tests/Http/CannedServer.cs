using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Aw.RemoteLink.Tests.Http;

/// <summary>A loopback HTTP server that gives one fixed answer per path and keeps what it was asked.</summary>
internal sealed class CannedServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal);
    private readonly List<string> _asked = [];
    private readonly Lock _lock = new();
    private readonly Task _serving;

    internal CannedServer()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _serving = Serve();
    }

    internal int Port { get; }

    /// <summary>Gets every request, head and body.</summary>
    internal IReadOnlyList<string> Asked
    {
        get
        {
            lock (_lock)
            {
                return [.. _asked];
            }
        }
    }

    internal CannedServer On(string path, string status, string body, string extraHeader = "X-Nothing: 1")
    {
        lock (_lock)
        {
            _answers[path] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"HTTP/1.1 {status}\r\n{extraHeader}\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}");
        }

        return this;
    }

    public async ValueTask DisposeAsync()
    {
        _listener.Stop();
        await _serving;
        _listener.Dispose();
    }

    private async Task Serve()
    {
        while (true)
        {
            try
            {
                using var one = await _listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
                await Answer(one.GetStream());
            }
            catch (IOException)
            {
                // The client went away: the next one.
            }
            catch (SocketException)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (InvalidOperationException)
            {
                // Stopped between two calls, or disposed.
                return;
            }
        }
    }

    private async Task Answer(NetworkStream stream)
    {
        var text = new StringBuilder();
        var buffer = new byte[8192];
        while (!Whole(text.ToString()))
        {
            var read = await stream.ReadAsync(buffer, TestContext.Current.CancellationToken);
            if (read == 0)
            {
                return;
            }

            _ = text.Append(Encoding.UTF8.GetString(buffer, 0, read));
        }

        string answer;
        lock (_lock)
        {
            _asked.Add(text.ToString());
            answer = _answers.GetValueOrDefault(text.ToString().Split(' ')[1], "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        }

        await stream.WriteAsync(Encoding.UTF8.GetBytes(answer), TestContext.Current.CancellationToken);
    }

    private static bool Whole(string text)
    {
        var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        if (end < 0)
        {
            return false;
        }

        var length = text.Split("\r\n").FirstOrDefault(static l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
        return length is null || text.Length - end - 4 >= int.Parse(length.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture);
    }
}
