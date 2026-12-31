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
/// carries the run's secret in X-Ui-Driver-Token. Calls are served one at a time, so the UI sees one verb after another. Bound directly to 127.0.0.1:0 via
/// <see cref="TcpListener"/> so macOS never stalls on <see cref="HttpListener"/> DNS resolution or a probe-then-rebind port race.
/// </summary>
internal sealed class DriverServer : IAsyncDisposable
{
    private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(10);

    private readonly TcpListener _listener;
    private readonly DriverHost _host;
    private readonly byte[] _secret;
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    private int _disposed;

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

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, value: 1) != 0)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            // Stopping the listener ends the pending accept.
        }
        finally
        {
            _listener.Dispose();
            _stop.Dispose();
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

            try
            {
                await AnswerAsync(client).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // why: nothing a request does may end the accept loop; a failure is logged and the next call is served
            catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
            {
                Console.Error.WriteLine("aw-ui-driver: a call failed after its answer: " + e.Message.ReplaceLineEndings(" "));
            }
        }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            await using (stream.ConfigureAwait(false))
            {
                try
                {
                    var request = await ReadRequestWithTimeoutAsync(stream).ConfigureAwait(false);
                    if (request is null)
                    {
                        return;
                    }

                    var reply = await AnswerOrFailureAsync(request).ConfigureAwait(false);
                    await LoopbackHttp.WriteResponseAsync(stream, reply, _stop.Token).ConfigureAwait(false);
                }
                catch (InvalidDataException e)
                {
                    await WriteBadRequestQuietlyAsync(stream, e.Message).ConfigureAwait(false);
                }
                catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
                {
                    // The caller went away mid-request or mid-answer, or the read timed out.
                }
            }
        }
    }

    private async Task<LoopbackRequest?> ReadRequestWithTimeoutAsync(NetworkStream stream)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        budget.CancelAfter(_readTimeout);
        return await LoopbackHttp.ReadRequestAsync(stream, budget.Token).ConfigureAwait(false);
    }

    private async Task WriteBadRequestQuietlyAsync(NetworkStream stream, string message)
    {
        try
        {
            await LoopbackHttp.WriteResponseAsync(stream, Failure(UiDriverErrors.Invalid.With(message)), _stop.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The caller went away before reading the error response.
        }
    }

    // A verb that throws (an exception on the UI thread, an answer that won't serialize) is AW-UIDRIVER-007 for that call, never the end of the server.
    private async Task<Reply> AnswerOrFailureAsync(LoopbackRequest request)
    {
        try
        {
            return await RouteAsync(request).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // why: see above, every failure of one call becomes that call's answer
        catch (Exception e) when (e is not OperationCanceledException)
#pragma warning restore CA1031
        {
            var message = e.Message.ReplaceLineEndings(" ");
            Console.Error.WriteLine("aw-ui-driver: " + request.Path + " failed: " + message);
            return Failure(UiDriverErrors.Failed.With(message));
        }
    }

    private async Task<Reply> RouteAsync(LoopbackRequest request)
    {
        if (!SecretOk(request.Headers.GetValueOrDefault(DriverEndpoint.TokenHeader)))
        {
            return Failure(UiDriverErrors.Unauthorized.With("the token is missing or wrong"));
        }

        if (request.Method == "GET" && request.Path == "/v1/ping")
        {
            return new Reply(200, "application/json", "{\"ok\":true}"u8.ToArray());
        }

        if (request.Method != "POST" || !request.Path.StartsWith("/v1/", StringComparison.Ordinal))
        {
            return Failure(UiDriverErrors.Invalid.With("POST /v1/<verb> with a JSON body"));
        }

        return await Verbs.RunAsync(request.Path["/v1/".Length..], request.Body, _host, _stop.Token).ConfigureAwait(false);
    }

    private bool SecretOk(string? given) => given is not null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), _secret);
}
