using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Packets.Core.Model;

/// <summary>
/// Canonical JSON bytes (spec §4c Digests, version 1): object keys sorted by ordinal, no whitespace, numbers as written,
/// and strings as System.Text.Json writes them with the Kernel profile's encoder (UnsafeRelaxedJsonEscaping). It sits
/// below both the packet digest and the scoping kind, so each can hash with it without naming the other.
/// CanonicalJsonTests pins the bytes; changing them needs a new digest version.
/// </summary>
public static class CanonicalJson
{
    private static readonly JsonWriterOptions _writer = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Indented = false };

    /// <summary>The canonical bytes of a JSON node: keys sorted by ordinal, no whitespace.</summary>
    /// <param name="node">The node.</param>
    /// <returns>UTF-8 bytes.</returns>
    public static byte[] Bytes(JsonNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, _writer))
        {
            Write(writer, node);
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void Write(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonObject obj:
                writer.WriteStartObject();
                foreach (var (key, value) in obj.OrderBy(static p => p.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(key);
                    Write(writer, value);
                }

                writer.WriteEndObject();
                break;
            case JsonArray array:
                writer.WriteStartArray();
                foreach (var item in array)
                {
                    Write(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                node.WriteTo(writer);
                break;
        }
    }
}
