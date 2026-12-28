using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Ui.Terminal;

/// <summary>The JSON of POST /sindri/attachments, both ways.</summary>
internal static class TerminalAttachmentMessages
{
    internal static byte[] Request(string session, string name, byte[] bytes)
    {
        using var buffer = new MemoryStream((bytes.Length / 3 * 4) + 256);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("session", session);
            writer.WriteString("name", name);
            writer.WriteBase64String("bytes", bytes);
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    internal static TerminalAttached Answer(bool ok, int status, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (ok && Text(root, "path") is { Length: > 0 } path)
            {
                return new TerminalAttached(path, Refusal: null, Held: root.TryGetProperty("held", out var held) && held.ValueKind == JsonValueKind.True);
            }

            if (Text(root, "detail") is { Length: > 0 } detail)
            {
                return new TerminalAttached(Path: null, detail);
            }
        }
        catch (JsonException)
        {
            // an answer that is not JSON says nothing beyond its status
        }

        var why = new StringBuilder("Sindri refused the file (HTTP ").Append(status).Append("). Nothing was sent.");
        return new TerminalAttached(Path: null, why.ToString());
    }

    private static string? Text(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
