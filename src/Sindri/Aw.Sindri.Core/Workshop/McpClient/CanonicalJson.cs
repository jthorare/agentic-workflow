using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Deterministic canonical JSON formatter and SHA-256 schema digest calculator for MCP tool pinning.</summary>
public static class CanonicalJson
{
    private const int MaxDepth = 16;

    /// <summary>Serializes a JSON value with recursively sorted object keys and no insignificant whitespace.</summary>
    /// <param name="element">The JSON element to canonicalize.</param>
    /// <returns>Canonical JSON text.</returns>
    public static string Format(JsonElement element)
    {
        var sb = new StringBuilder();
        Write(element, 0, sb);
        return sb.ToString();
    }

    /// <summary>Computes the lowercase SHA-256 hex digest of a tool's input schema JSON (empty/blank defaults to '{}').</summary>
    /// <param name="schemaJson">Raw inputSchema JSON text.</param>
    /// <returns>64-character lowercase hex SHA-256 digest.</returns>
    public static string SchemaDigest(string? schemaJson)
    {
        var canonical = "{}";
        if (!string.IsNullOrWhiteSpace(schemaJson))
        {
            using var doc = JsonDocument.Parse(schemaJson);
            canonical = Format(doc.RootElement);
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static void Write(JsonElement element, int depth, StringBuilder sb)
    {
        if (depth > MaxDepth)
        {
            _ = sb.Append("\"<depth>\"");
            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            WriteArray(element, depth, sb);
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            WriteObject(element, depth, sb);
        }
        else
        {
            WriteScalar(element, sb);
        }
    }

    private static void WriteScalar(JsonElement element, StringBuilder sb)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.True:
                _ = sb.Append("true");
                break;
            case JsonValueKind.False:
                _ = sb.Append("false");
                break;
            case JsonValueKind.Number:
                _ = sb.Append(element.GetRawText());
                break;
            case JsonValueKind.String:
                WriteEscapedString(element.GetString() ?? string.Empty, sb);
                break;
            case JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.Object or JsonValueKind.Array:
            default:
                _ = sb.Append("null");
                break;
        }
    }

    private static void WriteArray(JsonElement element, int depth, StringBuilder sb)
    {
        _ = sb.Append('[');
        var first = true;
        foreach (var item in element.EnumerateArray())
        {
            if (!first)
            {
                _ = sb.Append(',');
            }

            first = false;
            Write(item, depth + 1, sb);
        }

        _ = sb.Append(']');
    }

    private static void WriteObject(JsonElement element, int depth, StringBuilder sb)
    {
        _ = sb.Append('{');
        var properties = element.EnumerateObject().OrderBy(static p => p.Name, StringComparer.Ordinal);
        var first = true;
        foreach (var property in properties)
        {
            if (!first)
            {
                _ = sb.Append(',');
            }

            first = false;
            WriteEscapedString(property.Name, sb);
            _ = sb.Append(':');
            Write(property.Value, depth + 1, sb);
        }

        _ = sb.Append('}');
    }

    private static void WriteEscapedString(string value, StringBuilder sb) =>
        _ = sb.Append(JsonEncodedText.Encode(value).ToString() is var encoded ? $"\"{encoded}\"" : "\"\"");
}
