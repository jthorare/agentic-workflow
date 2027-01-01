using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Aw.Redaction;

// Writes a JSON body again, clean: a field with a secret name loses its whole value, every other text is cleaned.
internal static class SavedJson
{
    private static readonly JsonWriterOptions _options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // Null when the body is no JSON.
    public static string? Clean(IRedactor redactor, string json, Func<string, string> clean)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var buffer = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(buffer, _options))
            {
                Write(writer, document.RootElement, redactor, clean);
            }

            return Encoding.UTF8.GetString(buffer.WrittenSpan);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;   // no JSON, or a text with half a character in it
        }
    }

    private static void Write(Utf8JsonWriter writer, JsonElement value, IRedactor redactor, Func<string, string> clean)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            WriteObject(writer, value, redactor, clean);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            writer.WriteStartArray();
            foreach (var item in value.EnumerateArray())
            {
                Write(writer, item, redactor, clean);
            }

            writer.WriteEndArray();
        }
        else if (value.ValueKind == JsonValueKind.String)
        {
            writer.WriteStringValue(clean(value.GetString() ?? string.Empty));
        }
        else
        {
            value.WriteTo(writer);
        }
    }

    private static void WriteObject(Utf8JsonWriter writer, JsonElement value, IRedactor redactor, Func<string, string> clean)
    {
        writer.WriteStartObject();
        foreach (var field in value.EnumerateObject())
        {
            writer.WritePropertyName(clean(field.Name));
            if (SavedNames.IsSecret(redactor, field.Name))
            {
                writer.WriteStringValue(ScrubResult.SecretFieldText);
            }
            else
            {
                Write(writer, field.Value, redactor, clean);
            }
        }

        writer.WriteEndObject();
    }
}
