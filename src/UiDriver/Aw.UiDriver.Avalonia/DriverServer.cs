using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.UiDriver.Core;
using Aw.UiDriver.Core.Protocol;

namespace Aw.UiDriver.Avalonia;

/// <summary>
/// The loopback HTTP server: POST /v1/&lt;verb&gt; with a JSON body answers JSON (a screenshot answers image/png), GET /v1/ping answers {"ok":true}. Every call
/// carries the run's secret in X-Ui-Driver-Token. Verb calls are serialized one at a time, so the UI sees one verb after another, while connections are
/// accepted concurrently so an idle TCP socket never stalls pings or other callers. Bound directly to 127.0.0.1:0 via <see cref="TcpListener"/>.
/// </summary>
internal sealed class DriverServer : IAsyncDisposable
{
    private static readonly TimeSpan _ioTimeout = TimeSpan.FromSeconds(2);

    private readonly TcpListener _listener;
    private readonly DriverHost _host;
    private readonly byte[] _secret;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _verbGate = new(1, 1);
    private readonly Lock _stateGate = new();
    private readonly HashSet<TcpClient> _clients = [];
    private readonly HashSet<Task> _active = [];
    private Task _loop = Task.CompletedTask;
    private Task? _disposeTask;

    private DriverServer(TcpListener listener, string origin, DriverHost host, string secret)
    {
        _listener = listener;
        _host = host;
        Origin = origin;
        _secret = Encoding.UTF8.GetBytes(secret);
    }

    internal string Origin { get; }

    /// <summary>Starts listening on a kernel-assigned free loopback port.</summary>
    /// <param name="host">The verbs.</param>
    /// <param name="secret">The run's secret.</param>
    /// <returns>The running server, or null when no port could be bound.</returns>
    internal static DriverServer? Start(DriverHost host, string secret)
    {
#pragma warning disable CA2000 // why: listener ownership transfers to DriverServer (and is disposed on error below)
        var listener = new TcpListener(IPAddress.Loopback, 0);
#pragma warning restore CA2000
        try
        {
            listener.Start();
        }
        catch (SocketException)
        {
            listener.Dispose();
            return null;
        }

        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = new DriverServer(listener, string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}"), host, secret);
        server._loop = Task.Run(server.ServeAsync, CancellationToken.None);
        return server;
    }

    public ValueTask DisposeAsync()
    {
        lock (_stateGate)
        {
            return new ValueTask(_disposeTask ??= ShutdownAsync());
        }
    }

    internal static Reply Failure(Error error) =>
        new(
            error.Kind switch
            {
                ErrorKind.Invalid => 400,
                ErrorKind.Forbidden => 401,
                ErrorKind.NotFound => 404,
                ErrorKind.Timeout => 408,
                ErrorKind.Conflict or ErrorKind.RateLimited or ErrorKind.BudgetExceeded or ErrorKind.Unavailable => 500,
                _ => 500,
            },
            "application/json",
            AwJson.Serialize(new DriverFailure(error.Code, error.Message), UiDriverJson.Options));

    private async Task ShutdownAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        TcpClient[] open;
        lock (_stateGate)
        {
            open = [.. _clients];
        }

        Array.ForEach(open, static c => c.Dispose());
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // Stopping the listener ends the pending accept.
        }

        Task[] remaining;
        lock (_stateGate)
        {
            remaining = [.. _active];
        }

        await Task.WhenAll(remaining).ConfigureAwait(false);
        _listener.Dispose();
        _verbGate.Dispose();
        _stop.Dispose();
    }

    private async Task ServeAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException)
            {
                return;
            }

            StartConnection(client);
        }
    }

    private void StartConnection(TcpClient client)
    {
        lock (_stateGate)
        {
            if (_disposeTask is not null)
            {
                client.Dispose();
                return;
            }

            _ = _clients.Add(client);
            var task = Task.Run(() => RunConnectionAsync(client), CancellationToken.None);
            _ = _active.Add(task);
            _ = task.ContinueWith(RemoveTask, this, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    private static void RemoveTask(Task finished, object? state)
    {
        var server = (DriverServer)state!; // why: StartConnection always passes `this`
        lock (server._stateGate)
        {
            _ = server._active.Remove(finished);
        }
    }

    private async Task RunConnectionAsync(TcpClient client)
    {
        try
        {
            await AnswerAsync(client).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // why: nothing a request does may crash a background connection task; a failure is logged and other calls continue
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Console.Error.WriteLine("aw-ui-driver: a call failed after its answer: " + e.Message.ReplaceLineEndings(" "));
        }
        finally
        {
            lock (_stateGate)
            {
                _ = _clients.Remove(client);
            }

            client.Dispose();
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        client.NoDelay = true;
        var stream = client.GetStream();
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                using var leftover = new MemoryStream();
                while (!_stop.IsCancellationRequested)
                {
                    leftover.SetLength(0);
                    var head = await WithIoTimeoutAsync(ct => LoopbackHttp.ReadHeadAsync(stream, leftover, ct)).ConfigureAwait(false);
                    if (head is null)
                    {
                        return;
                    }

                    var (reply, keepAlive) = await DispatchAsync(head, stream, leftover).ConfigureAwait(false);
                    await WriteResponseWithTimeoutAsync(stream, reply, keepAlive).ConfigureAwait(false);
                    if (!keepAlive)
                    {
                        return;
                    }
                }
            }
            catch (InvalidDataException e)
            {
                await WriteBadRequestQuietlyAsync(stream, e.Message).ConfigureAwait(false);
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // The caller went away mid-request or mid-answer, or the I/O budget expired.
            }
        }
    }

    private async Task<T> WithIoTimeoutAsync<T>(Func<CancellationToken, Task<T>> operation)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        budget.CancelAfter(_ioTimeout);
        return await operation(budget.Token).ConfigureAwait(false);
    }

    private async Task WriteResponseWithTimeoutAsync(NetworkStream stream, Reply reply, bool keepAlive)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        budget.CancelAfter(_ioTimeout);
        await LoopbackHttp.WriteResponseAsync(stream, reply, keepAlive, budget.Token).ConfigureAwait(false);
    }

    private async Task WriteBadRequestQuietlyAsync(NetworkStream stream, string message)
    {
        try
        {
            await WriteResponseWithTimeoutAsync(stream, Failure(UiDriverErrors.Invalid.With(message)), keepAlive: false).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The caller went away before reading the error response.
        }
    }

    private async Task<(Reply Reply, bool KeepAlive)> DispatchAsync(LoopbackRequest head, NetworkStream stream, MemoryStream leftover)
    {
        if (!SecretOk(head.Headers.GetValueOrDefault(DriverEndpoint.TokenHeader)))
        {
            return (Failure(UiDriverErrors.Unauthorized.With("the token is missing or wrong")), false);
        }

        var canKeepAlive = !head.Headers.TryGetValue("Connection", out var conn) || !conn.Contains("close", StringComparison.OrdinalIgnoreCase);
        if (head.Method == "GET" && head.Path == "/v1/ping")
        {
            var hasBody = head.Headers.ContainsKey("Content-Length") || head.Headers.ContainsKey("Transfer-Encoding");
            return (new Reply(200, "application/json", "{\"ok\":true}"u8.ToArray()), canKeepAlive && !hasBody);
        }

        if (head.Method != "POST" || !head.Path.StartsWith("/v1/", StringComparison.Ordinal))
        {
            return (Failure(UiDriverErrors.Invalid.With("POST /v1/<verb> with a JSON body")), false);
        }

        var body = await WithIoTimeoutAsync(ct => LoopbackHttp.ReadBodyAsync(stream, leftover, head.Headers, ct)).ConfigureAwait(false);
        return (await RunVerbSerializedAsync(head.Path, body).ConfigureAwait(false), canKeepAlive);
    }

    // A verb that throws (an exception on the UI thread, an answer that won't serialize) is AW-UIDRIVER-007 for that call, never the end of the server.
    private async Task<Reply> RunVerbSerializedAsync(string path, byte[] body)
    {
        await _verbGate.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            return await Verbs.RunAsync(path["/v1/".Length..], body, _host, _stop.Token).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // why: see above, every failure of one call becomes that call's answer
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            var message = e.Message.ReplaceLineEndings(" ");
            Console.Error.WriteLine("aw-ui-driver: " + path + " failed: " + message);
            return Failure(UiDriverErrors.Failed.With(message));
        }
        finally
        {
            _ = _verbGate.Release();
        }
    }

    private bool SecretOk(string? given) => given is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), _secret);
}
