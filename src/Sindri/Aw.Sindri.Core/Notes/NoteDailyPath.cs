namespace Aw.Sindri.Core.Notes;

/// <summary>Where the note for one day lives, relative to the vault.</summary>
public static class NoteDailyPath
{
    /// <summary>Builds the vault-relative path of the note for <paramref name="date"/>.</summary>
    /// <param name="folder">The daily folder, or null for the vault root.</param>
    /// <param name="format">The file name format with "/" between nested parts, or null for "yyyy-MM-dd".</param>
    /// <param name="date">The day.</param>
    /// <returns>The path ending in ".md", or null when the folder or the format escapes the vault.</returns>
    public static string? Relative(string? folder, string? format, DateOnly date) =>
        throw new NotSupportedException();
}
