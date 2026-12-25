using System.Text.Json;
using System.Threading.Channels;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>
/// The terminal WebSocket (continued): the client's messages are read while earlier ones are still being typed, and what was read is typed also
/// when the connection goes, so a text is not left without its Enter (issue 6669).
/// </summary>
#pragma warning disable MA0182 // see TerminalSocketSession.cs
internal sealed partial class TerminalSocketSession
{
    private const int HeardAtMost = 256;
    private static readonly TimeSpan _typedWithin = TimeSpan.FromSeconds(15);

    private static async Task Hear(ITerminalChannel channel, ChannelWriter<string> heard, SemaphoreSlim pong, CancellationTokenSource stop)
    {
        // why: a cancelled receive aborts a WebSocket. After a close by Sindri it gets a moment to take the peer's answer
        using var listening = new CancellationTokenSource();
        var after = stop.Token.Register(() => listening.CancelAfter(_closeWithin));
        await using var unregistered = after.ConfigureAwait(false);
        try
        {
            while (await channel.Receive(listening.Token).ConfigureAwait(false) is { } message)
            {
                if (string.Equals(Kind(message), "pong", StringComparison.Ordinal))
                {
                    _ = pong.Release();   // here, not behind what a slow tmux is still being given
                }
                else
                {
                    await heard.WriteAsync(message, listening.Token).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the socket is closing
        }
        finally
        {
            _ = heard.TryComplete();
        }
    }

    /// <summary>Types what was heard until the client is done. The connection's end does not cancel this at once: what was heard is still typed, within a bound.</summary>
    private async ValueTask TypeHeard(IOpenTerminalPane pane, ITerminalChannel channel, ChannelReader<string> heard, SemaphoreSlim turn, CancellationToken stop)
    {
        using var typing = new CancellationTokenSource();
        var after = stop.Register(() => typing.CancelAfter(_typedWithin));
        await using var unregistered = after.ConfigureAwait(false);
        try
        {
            await TypeInTurns(pane, channel, heard, turn, typing.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            // A send hit the source's call budget while the socket was still open: close with a code, not silently.
            await CloseSoon(channel, 4017, SindriErrors.AgentPaneUnknown.Code + ": the pane did not answer in time").ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // the socket was already ending
        }
    }

    // why: the views of one session take turns, and one keeps its turn while it has more waiting: while tmux is slow, another view's text
    // does not come between a text and its Enter
    private static async ValueTask TypeInTurns(IOpenTerminalPane pane, ITerminalChannel channel, ChannelReader<string> heard, SemaphoreSlim turn, CancellationToken cancellationToken)
    {
        var held = false;
        try
        {
            await foreach (var message in heard.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
            {
                if (!held && Types(message))
                {
                    await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
                    held = true;
                }

                if (!await Apply(pane, channel, message, cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                if (held && heard.Count == 0)
                {
                    held = false;
                    _ = turn.Release();
                }
            }
        }
        finally
        {
            if (held)
            {
                _ = turn.Release();
            }
        }
    }

    private static bool Types(string message)
    {
        var kind = Kind(message);
        return string.Equals(kind, "key", StringComparison.Ordinal) || string.Equals(kind, "paste", StringComparison.Ordinal);
    }

    private static string? Kind(string message)
    {
        try
        {
            using var doc = JsonDocument.Parse(message);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("t", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
#pragma warning restore MA0182
