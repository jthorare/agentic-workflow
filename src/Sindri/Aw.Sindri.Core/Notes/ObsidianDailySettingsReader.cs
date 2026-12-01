using System.Text.Json;

namespace Aw.Sindri.Core.Notes;

/// <summary>Reads ".obsidian/daily-notes.json" (notes page spec §4.2). The file is untrusted: a vault may be a cloned repo or a folder someone else wrote.</summary>
public static class ObsidianDailySettingsReader
{
    /// <summary>The most bytes Sindri reads from the file.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>Takes "folder", "format" and "template" from the file's bytes and ignores every other key.</summary>
    /// <param name="json">The file's bytes.</param>
    /// <returns>The settings; null when the file is over 64 KiB, is not a JSON object, holds a non-text value for one of the three keys, or one of them escapes the vault ("..", an absolute path, a backslash, NUL).</returns>
    public static ObsidianDailySettings? Parse(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaxBytes)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { MaxDepth = 8 });
            return doc.RootElement.ValueKind == JsonValueKind.Object ? FromObject(doc.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ObsidianDailySettings? FromObject(JsonElement root)
    {
        if (!Text(root, "folder", out var folder) || !Text(root, "format", out var format) || !Text(root, "template", out var template))
        {
            return null;
        }

        var folderPath = folder is null ? null : NotePath.Normalize(folder);
        var templatePath = template is null ? null : NotePath.Normalize(template);
        var bad = Escapes(folder, folderPath) || Escapes(template, templatePath) || BadFormat(format);
        return bad ? null : new ObsidianDailySettings(NullIfEmpty(folderPath), format, NullIfEmpty(templatePath));
    }

    // a path that was given but doesn't normalize escapes the vault
    private static bool Escapes(string? given, string? normalized) => given is not null && normalized is null;

    private static bool BadFormat(string? format) =>
        format is not null && (format.Contains("..", StringComparison.Ordinal) || NotePath.Normalize(format) is null);

    private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    // false when the key holds something that is not text; a missing, null or blank key is a null value
    private static bool Text(JsonElement root, string key, out string? value)
    {
        value = null;
        if (!root.TryGetProperty(key, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return true;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        value = string.IsNullOrWhiteSpace(element.GetString()) ? null : element.GetString();
        return true;
    }
}
