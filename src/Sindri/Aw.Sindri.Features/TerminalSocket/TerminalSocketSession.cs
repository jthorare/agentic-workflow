using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>
/// One terminal WebSocket (agents spec §15.8, message table in docs/sindri/agents.md): hello within 3 s, ready, whole-screen frames,
/// keys, scroll, paste, size and attention in, ping every 15 s with a 10 s pong deadline. A key makes the source capture at once (perf D14).
/// It writes no frame or key to a log or the ledger.
/// </summary>
// why: internal; the Host's TerminalSocketEndpoint builds it through InternalsVisibleTo, and MA0182 only looks inside this assembly
#pragma warning disable MA0182
internal sealed partial class TerminalSocketSession(ITerminalPaneSource source, Func<string, bool> tokenOk, TimeProvider time, TerminalSocketLimiter? limiter = null)
{
    private const int MaxPasteBytes = 256 * 1024;
    private static readonly TimeSpan _helloWithin = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _pingEvery = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _pongWithin = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _closeWithin = TimeSpan.FromSeconds(1);

    /// <summary>Runs the socket until it closes.</summary>
    /// <param name="session">The session.</param>
    /// <param name="channel">The socket.</param>
    /// <param name="cancellationToken">Ends the session (Serve stopping closes with 1001).</param>
    /// <returns>A task that ends when the socket is closed.</returns>
    public async ValueTask Run(SessionRef session, ITerminalChannel channel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(channel);
        try
        {
            await RunSocket(session, channel, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await CloseSoon(channel, 1001, "Serve is stopping").ConfigureAwait(false);
        }
    }

    private async ValueTask RunSocket(SessionRef session, ITerminalChannel channel, CancellationToken cancellationToken)
    {
        var hello = await ReadHello(channel, cancellationToken).ConfigureAwait(false);
        if (hello is null)
        {
            return;
        }

        using var slot = limiter?.TryAcquire();
        if (limiter is not null && slot is null)
        {
            await channel.Close(4019, SindriErrors.AgentTerminalLimitReached.Code, cancellationToken).ConfigureAwait(false);
            return;
        }

        Result<IOpenTerminalPane> opened;
        try
        {
            opened = await source.Open(session, hello, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            opened = SindriErrors.AgentPaneUnknown.With("the pane source timed out");   // a call budget fired, not the caller: close with a code instead of throwing out of the endpoint
        }

        if (opened.IsError)
        {
            var code = opened.Error.Code;
            var closeCode = code == SindriErrors.AgentNoPane.Code ? 4015 : code == SindriErrors.AgentPaneUnknown.Code ? 4017 : 4016;
            // why: a 4017 reason also says what could not be asked, so the client can name it (#6394)
            await channel.Close(closeCode, closeCode == 4017 ? Reason(code, opened.Error.Message) : code, cancellationToken).ConfigureAwait(false);
            return;
        }

        var pane = opened.Value;
        await using (pane.ConfigureAwait(false))
        {
            await channel.Send(TerminalSocketText.Ready(pane.Host, pane.StartedBySindri, pane.Resizable, pane.ReadOnly), cancellationToken).ConfigureAwait(false);
            await Drive(pane, channel, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Pumps frames, pings and applies client messages until one of the three ends the socket.</summary>
    private async ValueTask Drive(IOpenTerminalPane pane, ITerminalChannel channel, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var pong = new SemaphoreSlim(0);
#pragma warning disable CA2025 // both tasks are awaited in the finally below (Task.WhenAll) before stop and pong are disposed
        var background = new[]
        {
            Task.Run(() => PumpFrames(pane, channel, stop), CancellationToken.None),
            Task.Run(() => Ping(channel, pong, stop), CancellationToken.None),
        };
#pragma warning restore CA2025
        try
        {
            await ReceiveLoop(pane, channel, pong, stop.Token).ConfigureAwait(false);
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            try
            {
                await Task.WhenAll(background).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // the pump and the pinger end by cancel
            }
        }
    }

    private async ValueTask<HostSize?> ReadHello(ITerminalChannel channel, CancellationToken cancellationToken)
    {
        using var within = new CancellationTokenSource(_helloWithin, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, within.Token);
        string? first;
        try
        {
            first = await channel.Receive(either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (within.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            await channel.Close(1008, "hello did not arrive in 3 s", cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (first is null)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(first);
            var root = doc.RootElement;
            var good = root.TryGetProperty("t", out var t) && t.GetString() == "hello"
                && root.TryGetProperty("token", out var token) && token.GetString() is { } text && tokenOk(text);
            if (!good)
            {
                await channel.Close(1008, SindriErrors.AuthRefused.Code, cancellationToken).ConfigureAwait(false);
                return null;
            }

            return new HostSize(Dimension(root, "cols", 120), Dimension(root, "rows", 36));
        }
        catch (JsonException)
        {
            await channel.Close(1008, SindriErrors.AuthRefused.Code, cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    private static int Dimension(JsonElement root, string name, int fallback) =>
        root.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : fallback;

    private async Task PumpFrames(IOpenTerminalPane pane, ITerminalChannel channel, CancellationTokenSource stop)
    {
        try
        {
            var dead = false;
            await foreach (var frame in pane.Frames(stop.Token).ConfigureAwait(false))
            {
                await channel.Send(TerminalSocketText.Frame(frame), stop.Token).ConfigureAwait(false);
                dead = frame.Dead;
            }

            if (!dead && !stop.IsCancellationRequested)
            {
                await CloseSoon(channel, 4016, SindriErrors.AgentPaneGone.Code).ConfigureAwait(false);
                await stop.CancelAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            // The source's own call budget fired, not the socket closing: the screen would freeze while pings keep passing, so close with a code.
            await CloseSoon(channel, 4017, SindriErrors.AgentPaneUnknown.Code + ": the pane did not answer in time").ConfigureAwait(false);
            await stop.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // the socket is closing
        }
    }

    private static async Task Answered(Task sent, SemaphoreSlim pong, CancellationToken cancellationToken)
    {
        await sent.ConfigureAwait(false);
        await pong.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    // why: a close reason holds 123 bytes of UTF-8 and .NET throws above that. The code stays whole and first; the detail is cut at a whole character
    private static string Reason(string code, string detail)
    {
        var head = code + ": ";
        var (room, length) = (123 - System.Text.Encoding.UTF8.GetByteCount(head), 0);
        foreach (var rune in detail.EnumerateRunes())
        {
            if ((room -= rune.Utf8SequenceLength) < 0)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return head + detail[..length];
    }

    // why: a peer that vanished may never take the close, and a stuck frame holds the channel; the close gets a moment, then the view ends without it
    private async Task CloseSoon(ITerminalChannel channel, int code, string reason)
    {
        using var within = new CancellationTokenSource(_closeWithin, time);
        try
        {
            await channel.Close(code, reason, within.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // the peer is not taking it
        }
    }

    private async Task Ping(ITerminalChannel channel, SemaphoreSlim pong, CancellationTokenSource stop)
    {
        try
        {
            while (true)
            {
                await Task.Delay(_pingEvery, time, stop.Token).ConfigureAwait(false);
                // why: the deadline covers the send too. A peer that vanished stops taking bytes, and the send then never finishes by itself
                var sent = channel.Send("""{"t":"ping"}""", stop.Token).AsTask();
                try
                {
                    await Answered(sent, pong, stop.Token).WaitAsync(_pongWithin, time, stop.Token).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    await CloseSoon(channel, 1001, "no pong in 10 s").ConfigureAwait(false);
                    await stop.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the socket is closing
        }
    }

    private async ValueTask ReceiveLoop(IOpenTerminalPane pane, ITerminalChannel channel, SemaphoreSlim pong, CancellationToken cancellationToken)
    {
        try
        {
            while (await channel.Receive(cancellationToken).ConfigureAwait(false) is { } message)
            {
                if (!await Apply(pane, channel, pong, message, cancellationToken).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // A send hit the source's call budget while the socket was still open: close with a code, not silently.
            await CloseSoon(channel, 4017, SindriErrors.AgentPaneUnknown.Code + ": the pane did not answer in time").ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // the pinger or the pump ended the socket
        }
    }
}
#pragma warning restore MA0182
