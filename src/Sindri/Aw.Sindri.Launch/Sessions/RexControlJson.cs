using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>The messages of Rex's control socket (`rex.control.v1`): one JSON object a message, as `rex` itself sends them. The methods are the ones `rex api describe` documents.</summary>
internal static class RexControlJson
{
    /// <summary>The protocol this speaks; a Rex that names another one is asked through its CLI.</summary>
    internal const string Protocol = "rex.control.v1";

    // why: escaping every non-ASCII letter would make a pasted text up to three times as long as the message Rex takes
    private static readonly JsonWriterOptions _plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The first message: who connects.</summary>
    internal static ReadOnlyMemory<byte> Hello() => Write(static json =>
    {
        json.WriteString("type", "hello");
        json.WriteStartObject("client");
        json.WriteString("kind", "cli");
        json.WriteString("platform", OperatingSystem.IsMacOS() ? "macos" : "linux");
        json.WriteString("name", "sindri");
        json.WriteString("version", "1");
        json.WriteEndObject();
        json.WriteNumber("api_revision", 31);
    });

    /// <summary>One request.</summary>
    /// <param name="id">The id its response repeats.</param>
    /// <param name="method">The method.</param>
    /// <param name="payload">Writes the payload's fields.</param>
    internal static ReadOnlyMemory<byte> Request(string id, string method, Action<Utf8JsonWriter> payload) => Write(json =>
    {
        json.WriteString("type", "request");
        json.WriteString("id", id);
        json.WriteString("method", method);
        json.WriteStartObject("payload");
        payload(json);
        json.WriteEndObject();
    });

    /// <summary>True for the answer to <see cref="Hello"/> of a Rex that speaks <see cref="Protocol"/>.</summary>
    /// <param name="message">The message.</param>
    internal static bool IsWelcome(JsonElement message) => Text(message, "type") == "welcome" && Text(message, "protocol") == Protocol;

    /// <summary>Writes the `key` object of `client.key` for one of <see cref="Core.Launch.TerminalKeys"/>.</summary>
    /// <param name="json">The payload.</param>
    /// <param name="key">The key's name (`Enter`, `C-c`).</param>
    /// <param name="action">`press` or `release`.</param>
    internal static void WriteKey(Utf8JsonWriter json, string key, string action)
    {
        var letter = key.Length == 3 && key[1] == '-' ? key[2] : (char?)null;
        json.WriteStartObject("key");
        json.WriteString("key", letter is { } l ? "key_" + l : Name(key));
        json.WriteString("mods", letter is null ? key == "BTab" ? "shift" : string.Empty : key[0] == 'C' ? "ctrl" : "alt");
        json.WriteString("consumed_mods", string.Empty);
        json.WriteString("text", string.Empty);
        json.WriteNumber("unshifted_codepoint", letter ?? 0);
        json.WriteBoolean("composing", value: false);
        json.WriteString("action", action);
        json.WriteEndObject();
    }

    /// <summary>A text field, or null.</summary>
    /// <param name="json">The object.</param>
    /// <param name="name">The field.</param>
    internal static string? Text(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>A whole number, or null.</summary>
    /// <param name="json">The object.</param>
    /// <param name="name">The field.</param>
    internal static long? Number(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    /// <summary>The first Unix socket among the `listeners` of a `server.status`, or null.</summary>
    /// <param name="status">The status.</param>
    internal static string? UnixSocket(JsonElement status) =>
        Items(status, "listeners")
            .Where(static l => Text(l, "transport") == "unix")
            .SelectMany(static l => Items(l, "addresses"))
            .Select(static a => a.ValueKind == JsonValueKind.String ? a.GetString() : null)
            .FirstOrDefault(static a => Path.IsPathRooted(a));

    private static JsonElement.ArrayEnumerator Items(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : default;

    private static string Name(string key) => key switch
    {
        "BTab" => "tab",
        "BSpace" => "backspace",
        "DC" => "delete",
        "Up" or "Down" or "Left" or "Right" => "arrow_" + key.ToLowerInvariant(),
        "PageUp" => "page_up",
        "PageDown" => "page_down",
        _ => key.ToLowerInvariant(),
    };

    private static ReadOnlyMemory<byte> Write(Action<Utf8JsonWriter> fields)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, _plain))
        {
            json.WriteStartObject();
            fields(json);
            json.WriteEndObject();
        }

        return buffer.WrittenMemory;
    }
}
