using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Sindri.Core.Json;

/// <summary>Safe <see cref="JsonObject"/> parsing and string-field reads shared across Sindri packages.</summary>
public static class JsonObjects
{
    /// <summary>Parses <paramref name="text"/> as a <see cref="JsonObject"/>, returning null when the text is malformed JSON or not an object.</summary>
    /// <param name="text">The JSON text.</param>
    /// <returns>The parsed object, or null.</returns>
    public static JsonObject? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)   // boundary: untrusted or non-JSON text parses as null
        {
            return null;
        }
    }

    /// <summary>Reads a string property from <paramref name="holder"/>, or null when missing or not a JSON string.</summary>
    /// <param name="holder">The JSON node holding the property.</param>
    /// <param name="field">The property name.</param>
    /// <returns>The string value, or null.</returns>
    public static string? Text(JsonNode holder, string field)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentNullException.ThrowIfNull(field);
        return holder[field] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }
}
