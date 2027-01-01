using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// One connection to Rex's control socket, attached to one session: the socket `rex` itself opens anew for every call. Kept open, a call takes about a millisecond instead of a process
/// (issue 5742). A connection that broke, or a call that got no answer in time, ends it for good; its owner then uses the CLI. It logs nothing.
/// </summary>
internal sealed class RexControl : IAsyncDisposable
{
    /// <summary>The longest message Rex takes (the `limits` of its welcome).</summary>
    internal const int MaxMessage = 1024 * 1024;

    private static readonly TimeSpan _within = TimeSpan.FromSeconds(3);
    private readonly ClientWebSocket _socket = new();
    private readonly HttpMessageInvoker _dial;
    private readonly TimeProvider _clock;
    private readonly CancellationTokenSource _over = new();
    private readonly CancellationToken _ended;
    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<RexReply>> _waiting = new(StringComparer.Ordinal);
    private Task _hearing = Task.CompletedTask;
    private int _last;

    private RexControl(string path, TimeProvider clock)
    {
        _clock = clock;
        _ended = _over.Token;
#pragma warning disable CA2000 // the invoker owns the handler and disposes it
        _dial = new HttpMessageInvoker(new SocketsHttpHandler { UseProxy = false, ConnectCallback = (_, cancellationToken) => Dial(path, cancellationToken) });
#pragma warning restore CA2000
    }

    /// <summary>False once the connection ended; a call then sends nothing.</summary>
    internal bool IsOpen => !_ended.IsCancellationRequested;

    /// <summary>Connects and attaches to <paramref name="session"/>, as every `rex` call on a block does.</summary>
    /// <param name="path">The server's Unix socket.</param>
    /// <param name="session">The session id.</param>
    /// <param name="clock">The clock the time limits run on.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <returns>The connection, or null when Rex can't be used this way.</returns>
    internal static async Task<RexControl?> Connect(string path, string session, TimeProvider clock, CancellationToken cancellationToken)
    {
#pragma warning disable CA2000 // the caller owns it when it is ready; the finally disposes it otherwise
        var control = new RexControl(path, clock);
#pragma warning restore CA2000
        var ready = false;
        try
        {
            ready = await control.Start(session, cancellationToken).ConfigureAwait(false);
            return ready ? control : null;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && IsBroken(e))
        {
            return null;
        }
        finally
        {
            if (!ready)
            {
                await control.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Sends one request and waits for its answer.</summary>
    /// <param name="method">The method, as `rex api list` names it.</param>
    /// <param name="payload">Writes the payload's fields.</param>
    /// <param name="cancellationToken">Stops waiting; the request may still reach Rex.</param>
    /// <returns>The answer.</returns>
    internal async Task<RexReply> Ask(string method, Action<Utf8JsonWriter> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var id = "s" + Interlocked.Increment(ref _last).ToString(CultureInfo.InvariantCulture);
        var message = RexControlJson.Request(id, method, payload);
        if (!IsOpen || message.Length > MaxMessage)
        {
            return RexReply.Refused;
        }

        try
        {
            return await Exchange(id, message).WaitAsync(_within, _clock, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && IsBroken(e))
        {
            await _over.CancelAsync().ConfigureAwait(false);
            return RexReply.Lost;
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _over.CancelAsync().ConfigureAwait(false);
        await _hearing.ConfigureAwait(false);
        _socket.Dispose();
        _dial.Dispose();
        _sending.Dispose();
        _over.Dispose();
    }

    private static bool IsBroken(Exception e) =>
        e is WebSocketException or IOException or SocketException or HttpRequestException or OperationCanceledException or TimeoutException or ObjectDisposedException or InvalidOperationException or JsonException;

    private static async ValueTask<Stream> Dial(string path, CancellationToken cancellationToken)
    {
#pragma warning disable CA2000 // the stream owns the socket; the catch disposes it otherwise
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
#pragma warning restore CA2000
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private async Task<bool> Start(string session, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(_within, _clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
        _socket.Options.AddSubProtocol(RexControlJson.Protocol);
        await _socket.ConnectAsync(new Uri("ws://rex/api/control"), _dial, either.Token).ConfigureAwait(false);
        await _socket.SendAsync(RexControlJson.Hello(), WebSocketMessageType.Text, endOfMessage: true, either.Token).ConfigureAwait(false);
        var buffer = new ArrayBufferWriter<byte>();
        if (!await Receive(buffer, either.Token).ConfigureAwait(false) || !Welcomed(buffer.WrittenMemory))
        {
            return false;
        }

        _hearing = Hear();
        return (await Ask("session.attach", json => json.WriteString("session_id", session), cancellationToken).ConfigureAwait(false)).Answered;
    }

    private static bool Welcomed(ReadOnlyMemory<byte> message)
    {
        using var welcome = JsonDocument.Parse(message);
        return RexControlJson.IsWelcome(welcome.RootElement);
    }

    private async Task<RexReply> Exchange(string id, ReadOnlyMemory<byte> message)
    {
        var answer = _waiting[id] = new TaskCompletionSource<RexReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            await _sending.WaitAsync(CancellationToken.None).ConfigureAwait(false);   // held for one send, which the end of the connection ends
            try
            {
                if (!IsOpen)
                {
                    return RexReply.Refused;   // it ended while this waited: nothing went out
                }

                await _socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, _ended).ConfigureAwait(false);
            }
            finally
            {
                _ = _sending.Release();
            }

            return await answer.Task.WaitAsync(_ended).ConfigureAwait(false);
        }
        finally
        {
            _ = _waiting.TryRemove(id, out _);
        }
    }

    // Reads until the connection ends: the answers, and the session's events, which nobody here needs.
    private async Task Hear()
    {
        var buffer = new ArrayBufferWriter<byte>();
        try
        {
            while (await Receive(buffer, _ended).ConfigureAwait(false))
            {
                Settle(buffer.WrittenMemory);
            }
        }
        catch (Exception e) when (IsBroken(e))
        {
            // the connection is over, whatever broke it
        }

        await _over.CancelAsync().ConfigureAwait(false);
    }

    private async Task<bool> Receive(ArrayBufferWriter<byte> buffer, CancellationToken cancellationToken)
    {
        buffer.ResetWrittenCount();
        while (buffer.WrittenCount <= 2 * MaxMessage)
        {
            var got = await _socket.ReceiveAsync(buffer.GetMemory(16 * 1024), cancellationToken).ConfigureAwait(false);
            if (got.MessageType == WebSocketMessageType.Close)
            {
                return false;
            }

            buffer.Advance(got.Count);
            if (got.EndOfMessage)
            {
                return true;
            }
        }

        return false;   // longer than Rex says it sends
    }

    private void Settle(ReadOnlyMemory<byte> message)
    {
        using var document = JsonDocument.Parse(message);
        var root = document.RootElement;
        if (RexControlJson.Text(root, "type") == "response" && RexControlJson.Text(root, "id") is { } id && _waiting.TryGetValue(id, out var answer))
        {
            // why: only an error says that nothing was typed; an answer of another shape must not type the text again
            _ = answer.TrySetResult(root.TryGetProperty("error", out _) ? RexReply.Refused : new RexReply(RexOutcome.Answered, root.TryGetProperty("payload", out var payload) ? payload.Clone() : default));
        }
    }
}
