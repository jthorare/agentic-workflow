namespace Aw.Sindri.Core.Notes;

/// <summary>Turns Obsidian's (moment.js) daily file name format into the .NET one that <see cref="NoteDailyPath"/> takes (notes page spec §4.2).</summary>
public static class NoteDailyFormat
{
    /// <summary>Converts a format such as "YYYY/MM/YYYY-MM-DD".</summary>
    /// <param name="moment">Obsidian's format: YYYY YY MMMM MMM MM M DD D dddd ddd, text in [brackets] as a literal, "/" between folders.</param>
    /// <returns>The .NET format, or null for any other letter, a time token, or text that escapes the vault; the caller refuses with SND-NOTE-002.</returns>
    public static string? ToDotNet(string moment) =>
        throw new NotSupportedException();
}
