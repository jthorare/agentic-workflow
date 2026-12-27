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

    private async Task Hear(ITerminalChannel channel, HeardMessages heard, SemaphoreSlim pong, TerminalTyping typing)
    {
        // why: the read lasts as long as typing may: what a peer that left had sent is still read and typed (issue 6976). A cancelled receive
        // aborts a WebSocket, so after a close by Sindri it gets a moment to take the peer's answer
        using var listening = new CancellationTokenSource();
        var after = typing.Token.Register(() => listening.CancelAfter(_closeWithin));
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

    // why: the views of one session take turns, and one keeps its turn while it has more waiting: while tmux is slow, another view's text
    // does not come between a text and its Enter
    private async ValueTask TypeInTurns(IOpenTerminalPane pane, ITerminalChannel channel, HeardMessages heard, SemaphoreSlim turn, CancellationToken cancellationToken)
    {
        var held = false;
        try
        {
            await foreach (var message in heard.ReadAll(CancellationToken.None).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!held && Types(message))
                {
                    await Take(turn, cancellationToken).ConfigureAwait(false);
                    held = true;
                }

                Note(message);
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

    // why: a step must not end an agent in whose input line a person's text stands (issue 6086)
    private void Note(string message)
    {
        if (input is not null && _session is { } session && Types(message))
        {
            input.Typed(session);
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
