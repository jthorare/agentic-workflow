using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.TerminalSocket;

/// <summary>The terminal WebSocket (continued): what each client message does to the pane (message table in docs/sindri/agents.md).</summary>
#pragma warning disable MA0182 // see TerminalSocketSession.cs
internal sealed partial class TerminalSocketSession
{
    /// <summary>Applies one client message. Returns false when the socket was closed for it.</summary>
    private static async ValueTask<bool> Apply(IOpenTerminalPane pane, ITerminalChannel channel, SemaphoreSlim pong, string message, CancellationToken cancellationToken)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(message);
        }
        catch (JsonException)
        {
            return true;   // not a message of the table: dropped
        }

        using (doc)
        {
            var root = doc.RootElement;
            var kind = root.TryGetProperty("t", out var t) ? t.GetString() : null;
            if (string.Equals(kind, "paste", StringComparison.Ordinal) && root.TryGetProperty("text", out var body) && body.GetString() is { } pasted)
            {
                return await Paste(pane, channel, pasted, cancellationToken).ConfigureAwait(false);
            }

            await Typed(pane, pong, kind, root, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private static async ValueTask Typed(IOpenTerminalPane pane, SemaphoreSlim pong, string? kind, JsonElement root, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case "key":
                await SendKeyOrText(pane, root, cancellationToken).ConfigureAwait(false);
                break;
            case "scroll" when ScrollBack(root) is { } rows:
                _ = await pane.Scroll(rows, cancellationToken).ConfigureAwait(false);   // the source clamps it to the history; a missing or fractional number is dropped
                break;
            case "wheel" when WheelDelta(root) is { } delta:
                _ = await pane.Wheel(delta, Dimension(root, "col", 0), Dimension(root, "row", 0), cancellationToken).ConfigureAwait(false);
                break;
            case "size":
                _ = await pane.Resize(new HostSize(Dimension(root, "cols", 0), Dimension(root, "rows", 0)), cancellationToken).ConfigureAwait(false);
                break;
            case "attention" when Attention(root) is { } attention:
                pane.Attend(attention);   // how often the source captures; a state outside the three is dropped
                break;
            case "pong":
                _ = pong.Release();
                break;
            default:
                break;
        }
    }

    private static async ValueTask SendKeyOrText(IOpenTerminalPane pane, JsonElement root, CancellationToken cancellationToken)
    {
        if (root.TryGetProperty("key", out var key) && key.GetString() is { } name)
        {
            _ = await pane.SendKey(name, cancellationToken).ConfigureAwait(false);   // a name outside the list is dropped: no echo
        }
        else if (root.TryGetProperty("text", out var text) && text.GetString() is { } literal)
        {
            _ = await pane.SendText(literal, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The attention an attention message names ('focused', 'visible' or 'hidden'), or null for any other state.</summary>
    private static PaneAttention? Attention(JsonElement root) =>
        (root.TryGetProperty("state", out var state) && state.ValueKind == JsonValueKind.String ? state.GetString() : null) switch
        {
            "focused" => PaneAttention.Focused,
            "visible" => PaneAttention.Visible,
            "hidden" => PaneAttention.Hidden,
            _ => null,
        };

    /// <summary>The rows a scroll message asks for, or null when 'back' is missing or not a whole number.</summary>
    private static int? ScrollBack(JsonElement root) =>
        root.TryGetProperty("back", out var back) && back.ValueKind == JsonValueKind.Number && back.TryGetInt64(out var rows) ? (int)Math.Clamp(rows, 0, int.MaxValue) : null;

    /// <summary>The signed row delta a wheel message asks for, or null when 'delta' is missing, zero, or not a whole number.</summary>
    private static int? WheelDelta(JsonElement root) =>
        root.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Number && delta.TryGetInt64(out var rows) && rows != 0
            ? (int)Math.Clamp(rows, -200, 200)
            : null;

    private static async ValueTask<bool> Paste(IOpenTerminalPane pane, ITerminalChannel channel, string pasted, CancellationToken cancellationToken)
    {
        if (Encoding.UTF8.GetByteCount(pasted) > MaxPasteBytes)
        {
            await channel.Close(1009, "paste is over 256 KiB", cancellationToken).ConfigureAwait(false);
            return false;
        }

        _ = await pane.Paste(pasted, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
#pragma warning restore MA0182
