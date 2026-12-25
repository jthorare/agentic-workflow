using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>A stored JSON value as the text the page shows.</summary>
internal static class WorkflowJson
{
    // the code block's config field (CodeBlock in Aw.Sindri.Core)
    private const string CodeField = "code";

    /// <summary>
    /// A value as indented JSON (written by hand, so no serializer metadata is needed); a string as itself; empty for none. A value that holds a text of several lines (a plan) is not
    /// written as JSON, which would show it as one line full of escapes: each field reads under its name, with its real line breaks (issue 6444).
    /// </summary>
    /// <param name="value">The served value.</param>
    /// <returns>The text.</returns>
    internal static string Pretty(JsonElement? value)
    {
        if (value is not { } element || element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return string.Empty;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString() ?? string.Empty;
        }

        return HasLines(element) ? Readable(string.Empty, element) : Write(element.WriteTo);
    }

    /// <summary>
    /// A step's input with its code body taken out: an object with a string "code" (a code step's interpolated config) gives that body as written, with real line breaks,
    /// and the rest of the object as indented JSON (empty when the body is all there is). Any other input gives no code and <see cref="Pretty"/>'s text.
    /// </summary>
    /// <param name="value">The served input.</param>
    /// <returns>The code body, or empty, and the rest as the page shows it.</returns>
    internal static (string Code, string Input) CodeAndRest(JsonElement? value)
    {
        if (value is not { ValueKind: JsonValueKind.Object } element || !element.TryGetProperty(CodeField, out var code) || code.ValueKind != JsonValueKind.String)
        {
            return (string.Empty, Pretty(value));
        }

        var rest = element.EnumerateObject().Where(static p => !string.Equals(p.Name, CodeField, StringComparison.Ordinal)).ToList();
        if (rest.Exists(static p => HasLines(p.Value)))
        {
            return (code.GetString() ?? string.Empty, string.Join("\n\n", rest.Select(static p => Readable(p.Name, p.Value))));
        }

        var text = rest.Count == 0 ? string.Empty : Write(writer =>
        {
            writer.WriteStartObject();
            foreach (var property in rest)
            {
                property.WriteTo(writer);
            }

            writer.WriteEndObject();
        });
        return (code.GetString() ?? string.Empty, text);
    }

    private static bool HasLines(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString()?.Contains('\n', StringComparison.Ordinal) == true;
        }

        if (element.ValueKind == JsonValueKind.Object)
        {
            return element.EnumerateObject().Any(static p => HasLines(p.Value));
        }

        return element.ValueKind == JsonValueKind.Array && element.EnumerateArray().Any(HasLines);
    }

    // "name: value" for a short field; "name:" over its lines for a long text; a field inside another is "outer.inner" or "outer[0]"
    private static string Readable(string name, JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            var text = element.GetString()?.ReplaceLineEndings("\n") ?? string.Empty;
            return name.Length == 0 ? text : name + (HasLines(element) ? ":\n" : ": ") + text;
        }

        if (!HasLines(element))
        {
            return name + ": " + Write(element.WriteTo);
        }

        var parts = element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject().Select(p => Readable(name.Length == 0 ? p.Name : name + "." + p.Name, p.Value))
            : element.EnumerateArray().Select((item, index) => Readable(string.Create(CultureInfo.InvariantCulture, $"{name}[{index}]"), item));
        return string.Join("\n\n", parts);
    }

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
