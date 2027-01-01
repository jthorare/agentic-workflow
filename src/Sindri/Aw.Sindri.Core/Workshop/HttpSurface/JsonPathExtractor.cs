using System.Globalization;
using System.Text.Json;

namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Extracts bounded JSON-path entries from response payloads for HTTP X-Ray inspection and capsule checks.</summary>
public static class JsonPathExtractor
{
    /// <summary>Maximum nesting depth traversed while flattening JSON.</summary>
    public const int MaxDepth = 6;

    /// <summary>Maximum flattened entries emitted per payload.</summary>
    public const int MaxPaths = 32;

    /// <summary>Default maximum length kept per extracted string value.</summary>
    public const int DefaultMaxValueLength = 80;

    private const int MaxKeyLength = 48;
    private const int MaxArrayItems = 6;
    private const int MaxNumberLength = 64;

    /// <summary>Flattens a JSON payload into depth- and count-bounded '$.path' entries.</summary>
    /// <param name="rawJson">The raw JSON response body.</param>
    /// <param name="maxValueLength">Maximum characters retained per string value.</param>
    /// <returns>The extracted path entries, or an empty list when the payload is blank or not valid JSON.</returns>
    public static IReadOnlyList<JsonPathEntry> Flatten(string rawJson, int maxValueLength = DefaultMaxValueLength)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return [];
        }

        var limit = Math.Max(1, maxValueLength);
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var entries = new List<JsonPathEntry>();
            Walk(doc.RootElement, "$", 0, limit, entries);
            return entries;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Normalizes a selector with or without the 'json:' prefix to its bare '$.path' form.</summary>
    /// <param name="jsonPath">The path or selector.</param>
    /// <returns>The normalized JSON path.</returns>
    public static string NormalizePath(string jsonPath)
    {
        ArgumentNullException.ThrowIfNull(jsonPath);
        var trimmed = jsonPath.Trim();
        return trimmed.StartsWith("json:", StringComparison.Ordinal) ? trimmed[5..] : trimmed;
    }

    /// <summary>Finds one extracted entry by path (accepting either '$.field' or 'json:$.field').</summary>
    /// <param name="entries">The extracted entries.</param>
    /// <param name="jsonPath">The requested JSON path.</param>
    /// <returns>The matching entry, or null when absent.</returns>
    public static JsonPathEntry? Find(IReadOnlyList<JsonPathEntry> entries, string jsonPath)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var want = NormalizePath(jsonPath);
        return entries.FirstOrDefault(e => string.Equals(e.Path, want, StringComparison.Ordinal));
    }

    private static void Walk(JsonElement element, string prefix, int depth, int maxValueLength, List<JsonPathEntry> output)
    {
        if (depth >= MaxDepth || output.Count >= MaxPaths)
        {
            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            WalkArray(element, prefix, depth, maxValueLength, output);
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            WalkObject(element, prefix, depth, maxValueLength, output);
        }
        else
        {
            output.Add(new JsonPathEntry(prefix, FormatScalar(element, maxValueLength)));
        }
    }

    private static string FormatScalar(JsonElement element, int maxValueLength) =>
        element.ValueKind switch
        {
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => Truncate(element.GetRawText(), MaxNumberLength),
            JsonValueKind.String => Truncate(element.GetString() ?? string.Empty, maxValueLength),
            JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.Object or JsonValueKind.Array => "null",
            _ => "null",
        };

    private static void WalkArray(JsonElement element, string prefix, int depth, int maxValueLength, List<JsonPathEntry> output)
    {
        var count = element.GetArrayLength();
        output.Add(new JsonPathEntry($"{prefix}.length", count.ToString(CultureInfo.InvariantCulture)));
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            if (index >= MaxArrayItems || output.Count >= MaxPaths)
            {
                break;
            }

            Walk(item, string.Create(CultureInfo.InvariantCulture, $"{prefix}[{index}]"), depth + 1, maxValueLength, output);
            index++;
        }
    }

    private static void WalkObject(JsonElement element, string prefix, int depth, int maxValueLength, List<JsonPathEntry> output)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (output.Count >= MaxPaths)
            {
                break;
            }

            var key = Truncate(property.Name, MaxKeyLength);
            Walk(property.Value, $"{prefix}.{key}", depth + 1, maxValueLength, output);
        }
    }

    private static string Truncate(string value, int limit) => value.Length <= limit ? value : value[..limit];
}
