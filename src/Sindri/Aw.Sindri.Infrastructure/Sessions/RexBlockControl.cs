using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>What an open pane asks Rex about its one block, over a kept connection (<see cref="RexControl"/>).</summary>
/// <param name="control">The connection; this owns it.</param>
/// <param name="session">The session id.</param>
/// <param name="block">The block id.</param>
internal sealed class RexBlockControl(RexControl control, string session, string block) : IAsyncDisposable
{
    private const int First = 256 * 1024;   // bytes: a history up to this comes in one answer
    private const int Tail = 512 * 1024;   // of a longer one only the newest part is read: Rex keeps up to 64 MiB
    private const int Longest = 4 * 1024 * 1024;   // read at most, for a view that stays scrolled back while the program prints on
    private readonly RexControl _control = control;
    private long? _from;   // where the last capture's read started

    /// <summary>False once the connection ended.</summary>
    internal bool Open => _control.IsOpen;

    /// <summary>Reads the rows and the modes that matter for scrolling.</summary>
    /// <param name="scrolled">True while the view shows older rows: they stay in the read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The screen, or null when Rex gave none: the CLI then says why.</returns>
    internal async Task<RexScreen?> Capture(bool scrolled, CancellationToken cancellationToken)
    {
        var reply = await Method("format", static json =>
        {
            json.WriteString("format", "vt");
            json.WriteBoolean("trim", value: true);
            json.WriteBoolean("extra_modes", value: true);
            json.WriteNumber("max_bytes", First);
        }, cancellationToken).ConfigureAwait(false);
        if (RexControlJson.Text(reply.Payload, "content") is not { } content)
        {
            return null;
        }

        var screen = RexScreen.Read(content);
        if (RexControlJson.Number(reply.Payload, "id") is not { } id)
        {
            _from = 0;
            return screen;
        }

        // why: rows are counted from where the read starts, so it starts at the same place until that gets too far back
        var total = RexControlJson.Number(reply.Payload, "total") ?? 0;
        var from = _from is { } last && last <= total && total - last <= (scrolled ? Longest : 2 * Tail) ? last : Math.Max(0, total - Tail);
        _from = from;
        if (await Rest(id, from, cancellationToken).ConfigureAwait(false) is not { } rest)
        {
            return null;
        }

        return from == 0 ? RexScreen.Read(rest) : screen with { Text = rest, From = from };
    }

    /// <summary>Types text as it is.</summary>
    internal Task<RexReply> Type(string text, CancellationToken cancellationToken) => Method("write", json => json.WriteString("data", text), cancellationToken);

    /// <summary>Pastes text: Rex brackets it for a program that asked for that, so a paste of three lines is not three times Enter.</summary>
    internal Task<RexReply> Paste(string text, CancellationToken cancellationToken) => Event("paste", json => json.WriteString("text", text), cancellationToken);

    /// <summary>Presses and releases one of <see cref="Core.Launch.TerminalKeys"/>.</summary>
    internal async Task<RexReply> Key(string key, CancellationToken cancellationToken)
    {
        var pressed = await Ask("client.key", json => RexControlJson.WriteKey(json, key, "press"), cancellationToken).ConfigureAwait(false);
        if (pressed.Answered)
        {
            _ = await Ask("client.key", json => RexControlJson.WriteKey(json, key, "release"), cancellationToken).ConfigureAwait(false);
        }

        return pressed;
    }

    /// <summary>Turns the wheel one notch over a cell; Rex writes the mouse report the program asked for.</summary>
    /// <param name="up">True for up.</param>
    /// <param name="column">The cell's column from 0.</param>
    /// <param name="row">The cell's row from 0.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    internal Task<RexReply> Wheel(bool up, int column, int row, CancellationToken cancellationToken) => Event("wheel", json =>
    {
        json.WriteNumber("delta_y", up ? -1 : 1);
        json.WriteString("delta_mode", "line");
        json.WriteNumber("x", column);
        json.WriteNumber("y", row);
    }, cancellationToken);

    /// <summary>The block's own size, which can differ from the view's.</summary>
    internal async Task<(int Columns, int Rows)?> Size(CancellationToken cancellationToken)
    {
        var size = (await Method("size", static _ => { }, cancellationToken).ConfigureAwait(false)).Payload;
        return RexControlJson.Number(size, "columns") is > 0 and <= 10_000 and var columns && RexControlJson.Number(size, "rows") is > 0 and <= 10_000 and var rows ? ((int)columns, (int)rows) : null;
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync() => _control.DisposeAsync();

    private async Task<string?> Rest(long id, long from, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        for (var (at, end) = (await Start(id, from, cancellationToken).ConfigureAwait(false), false); !end;)
        {
            var part = await Read(id, at, 960 * 1024, cancellationToken).ConfigureAwait(false);
            if (RexControlJson.Text(part, "data") is not { } data || text.Length > Longest)
            {
                return null;
            }

            _ = text.Append(data);
            at += Encoding.UTF8.GetByteCount(data);
            end = data.Length == 0 || (part.TryGetProperty("eof", out var last) && last.ValueKind == JsonValueKind.True);
        }

        var rows = text.ToString();
        return from == 0 ? rows : rows[(rows.IndexOf('\n', StringComparison.Ordinal) + 1)..];   // the read starts inside a row
    }

    // why: Rex answers a read that starts inside a character with U+FFFD, which is longer than what it stands for, so the next read would start too far on
    private async Task<long> Start(long id, long at, CancellationToken cancellationToken)
    {
        for (var tries = 0; tries < 3; tries++)
        {
            var part = await Read(id, at + tries, 64, cancellationToken).ConfigureAwait(false);
            if (RexControlJson.Text(part, "data") is { } data && !data.StartsWith('\uFFFD'))
            {
                return at + tries;
            }
        }

        return at + 3;
    }

    private async Task<JsonElement> Read(long id, long at, int most, CancellationToken cancellationToken) => (await Method("blob_read", json =>
    {
        json.WriteNumber("id", id);
        json.WriteNumber("offset", at);
        json.WriteNumber("max_bytes", most);
    }, cancellationToken).ConfigureAwait(false)).Payload;

    private Task<RexReply> Method(string method, Action<Utf8JsonWriter> arguments, CancellationToken cancellationToken) => Ask("block.method", json =>
    {
        json.WriteString("method", method);
        json.WriteStartObject("args");
        arguments(json);
        json.WriteEndObject();
    }, cancellationToken);

    private Task<RexReply> Event(string type, Action<Utf8JsonWriter> payload, CancellationToken cancellationToken) => Ask("block.event", json =>
    {
        json.WriteStartObject("event");
        json.WriteString("type", type);
        json.WriteStartObject("payload");
        payload(json);
        json.WriteEndObject();
        json.WriteEndObject();
    }, cancellationToken);

    private Task<RexReply> Ask(string method, Action<Utf8JsonWriter> payload, CancellationToken cancellationToken) => _control.Ask(method, json =>
    {
        json.WriteString("session_id", session);
        json.WriteString("block_id", block);
        payload(json);
    }, cancellationToken);
}
