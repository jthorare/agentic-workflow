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
            : Variable.Replace(template, m => m.Groups["v"].Value switch
            {
                "title" => title,
                "time" => time.ToString("HH:mm", CultureInfo.InvariantCulture),
                _ => Tokens.Replace(m.Groups["f"].Value, t => Token(t.Value, date, time)),
            });

    // Obsidian spells formats the moment.js way: YYYY, MM, DD, dddd; text in [brackets] is literal.
    private static string Token(string token, DateOnly date, TimeOnly time) => token switch
    {
        ['[', .. var literal, ']'] => literal,
        "HH" or "mm" => time.ToString(token, CultureInfo.InvariantCulture),
        _ => date.ToString(DotNetToken(token), CultureInfo.InvariantCulture),
    };

    /// <summary>The .NET custom format of one moment date token; a single letter gets "%" so .NET does not read it as a standard format. MMMM, MMM, MM, dddd, ddd, HH and mm read the same in both.</summary>
    /// <param name="token">A token the pattern of <see cref="TokenPattern"/> matched.</param>
    /// <returns>The .NET format.</returns>
    internal static string DotNetToken(string token) => token switch
    {
        "YYYY" => "yyyy",
        "YY" => "yy",
        "M" => "%M",
        "D" => "%d",
        "DD" => "dd",
        _ => token,
    };

    /// <summary>The moment tokens and [literal] escapes this toolkit knows.</summary>
    /// <returns>The pattern.</returns>
    internal static Regex TokenPattern() => Tokens;

    [GeneratedRegex(@"\{\{(?<v>title|time|date:(?<f>[^}]*))\}\}", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Variable { get; }

    [GeneratedRegex(@"\[[^\]]*\]|YYYY|YY|MMMM|MMM|MM|M|dddd|ddd|DD|D|HH|mm", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Tokens { get; }
}
