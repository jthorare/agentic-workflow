using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>
/// The terminal WebSocket (continued): the client's messages are read while earlier ones are still being typed, and what was read is typed also
/// when the peer's connection goes, so a text is not left without its Enter (issue 6669). See <see cref="TerminalTyping"/> for when it is not.
/// </summary>
#pragma warning disable MA0182 // see TerminalSocketSession.cs
internal sealed partial class TerminalSocketSession
{
    private static readonly TimeSpan _turnWithin = TimeSpan.FromSeconds(5);   // the call budget of the pane sources

    private async Task Hear(ITerminalChannel channel, HeardMessages heard, SemaphoreSlim pong, TerminalTyping typing, CancellationToken stop)
    {
        // why: a cancelled receive aborts a WebSocket. After a close by Sindri it gets a moment to take the peer's answer
        using var listening = new CancellationTokenSource();
        var after = stop.Register(() => listening.CancelAfter(_closeWithin));
        await using var unregistered = after.ConfigureAwait(false);
        try
        {
            while (await channel.Receive(listening.Token).ConfigureAwait(false) is { } message)
            {
                if (string.Equals(Kind(message), "pong", StringComparison.Ordinal))
                {
                    _ = pong.Release();   // here, not behind what a slow tmux is still being given
                }
                else if (!heard.TryAdd(message))
                {
                    typing.Drop();
                    await CloseSoon(channel, 4017, SindriErrors.AgentPaneUnknown.Code + ": too much typed waits for the pane").ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // the socket is closing
        }
        finally
        {
            typing.End();
            heard.Complete();
        }
    }

    /// <summary>Types what was heard until the client is done, or <paramref name="typing"/> says no more.</summary>
    private async ValueTask TypeHeard(IOpenTerminalPane pane, ITerminalChannel channel, HeardMessages heard, SemaphoreSlim turn, TerminalTyping typing)
    {
        try
        {
            await TypeInTurns(pane, channel, heard, turn, typing.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!typing.Token.IsCancellationRequested)
        {
            // The turn or a send hit the call budget while the socket was still open: close with a code, not silently.
            await CloseSoon(channel, 4017, SindriErrors.AgentPaneUnknown.Code + ": the pane did not answer in time").ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // the socket is ending
        }
    }

    // why: the views of one session take turns, and one keeps its turn while the line it types has more waiting: while tmux is slow, another
    // view's text does not come between a text and its Enter. Enter ends the turn, so a view with many lines waiting lets another view in
    private async ValueTask TypeInTurns(IOpenTerminalPane pane, ITerminalChannel channel, HeardMessages heard, SemaphoreSlim turn, CancellationToken cancellationToken)
    {
        var held = false;
        var again = false;   // this view gave the turn away with more waiting
        try
        {
            await foreach (var message in heard.ReadAll(CancellationToken.None).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!held && Types(message))
                {
                    // why: what waits was heard in time and is typed as if the turn was kept, so this wait has no limit of its own
                    await (again ? turn.WaitAsync(cancellationToken) : Take(turn, cancellationToken).AsTask()).ConfigureAwait(false);
                    held = true;
                }

                if (!await Apply(pane, channel, message, cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                var more = heard.Count > 0;
                if (held && (!more || EndsLine(message)))
                {
                    held = false;
                    again = true;
                    _ = turn.Release();
                }

                again &= more;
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

    // why: a view that waits longer than a call may take would type long after the person did: it types nothing
    private async ValueTask Take(SemaphoreSlim turn, CancellationToken cancellationToken)
    {
        if (await turn.WaitAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        using var within = new CancellationTokenSource(_turnWithin, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, within.Token);
        await turn.WaitAsync(either.Token).ConfigureAwait(false);
    }

    private static bool Types(string message)
    {
        var kind = Kind(message);
        return string.Equals(kind, "key", StringComparison.Ordinal) || string.Equals(kind, "paste", StringComparison.Ordinal);
    }

    private static bool EndsLine(string message) => string.Equals(Field(message, "key"), "Enter", StringComparison.Ordinal);

    private static string? Kind(string message) => Field(message, "t");

    private static string? Field(string message, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(message);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
#pragma warning restore MA0182
