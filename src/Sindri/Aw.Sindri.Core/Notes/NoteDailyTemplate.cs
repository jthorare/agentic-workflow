using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Notes;

/// <summary>Fills the daily template for a new day (notes page spec §4.2): Obsidian's {{title}}, {{date:FORMAT}} and {{time}}.</summary>
public static partial class NoteDailyTemplate
{
    /// <summary>Renders the text of a new daily note.</summary>
    /// <param name="template">The owner's template text, or null or blank for the built-in one (## Today, ## Captured).</param>
    /// <param name="title">The note's title: its file name without ".md".</param>
    /// <param name="date">The day.</param>
    /// <param name="time">The time the note is made.</param>
    /// <returns>The text to write; an unknown variable stays as typed.</returns>
    public static string Render(string? template, string title, DateOnly date, TimeOnly time) =>
        string.IsNullOrWhiteSpace(template)
            ? "## Today\n\n## Captured\n"
            : Variable().Replace(template, m => m.Groups[1].Value switch
            {
                "title" => title,
                "time" => time.ToString("HH:mm", CultureInfo.InvariantCulture),
                _ => Tokens().Replace(m.Groups[2].Value, t => Token(t.Value, date, time)),
            });

    // Obsidian spells formats the moment.js way: YYYY, MM, DD, dddd; text in [brackets] is literal.
    private static string Token(string token, DateOnly date, TimeOnly time) => token switch
    {
        ['[', .. var literal, ']'] => literal,
        "YYYY" => date.ToString("yyyy", CultureInfo.InvariantCulture),
        "YY" => date.ToString("yy", CultureInfo.InvariantCulture),
        "M" => date.ToString("%M", CultureInfo.InvariantCulture),
        "D" => date.ToString("%d", CultureInfo.InvariantCulture),
        "DD" => date.ToString("dd", CultureInfo.InvariantCulture),
        "HH" or "mm" => time.ToString(token, CultureInfo.InvariantCulture),
        _ => date.ToString(token, CultureInfo.InvariantCulture),   // MMMM, MMM, MM, dddd, ddd, and a literal read the same in .NET
    };

    [GeneratedRegex(@"\{\{(title|time|date:([^}]*))\}\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Variable();

    [GeneratedRegex(@"\[[^\]]*\]|YYYY|YY|MMMM|MMM|MM|M|dddd|ddd|DD|D|HH|mm", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Tokens();
}
