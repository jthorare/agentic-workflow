using System.Globalization;

namespace Aw.Sindri.Core.Notes;

/// <summary>Where the note for one day lives, relative to the vault.</summary>
public static class NoteDailyPath
{
    private const string DefaultFormat = "yyyy-MM-dd";

    /// <summary>Builds the vault-relative path of the note for <paramref name="date"/>.</summary>
    /// <param name="folder">The daily folder, or null for the vault root.</param>
    /// <param name="format">The file name format with "/" between nested parts, or null for "yyyy-MM-dd".</param>
    /// <param name="date">The day.</param>
    /// <returns>The path ending in ".md", or null when the folder or the format escapes the vault.</returns>
    public static string? Relative(string? folder, string? format, DateOnly date)
    {
        var folderParts = Parts(folder);
        var formatParts = Parts(string.IsNullOrWhiteSpace(format) ? DefaultFormat : format);
        if (folderParts is null || formatParts is null || formatParts.Count == 0)
        {
            return null;
        }

        var names = formatParts.Select(p => date.ToString(p, CultureInfo.InvariantCulture));
        return string.Join('/', folderParts.Concat(names)) + ".md";
    }

    private static List<string>? Parts(string? path)
    {
        if (path is null)
        {
            return [];
        }

        if (path.Contains('\\', StringComparison.Ordinal) || path.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Any(p => string.Equals(p, ".", StringComparison.Ordinal) || string.Equals(p, "..", StringComparison.Ordinal)) ? null : [.. parts];
    }
}
