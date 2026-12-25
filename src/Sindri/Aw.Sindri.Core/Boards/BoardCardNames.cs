namespace Aw.Sindri.Core.Boards;

/// <summary>What a card is called in one line of text outside its board.</summary>
public static class BoardCardNames
{
    // why: the same rules as the board's card headings (the app can't reference this assembly, so it has its own copy)
    private static readonly char[] _joiners = [' ', '\t', ':', '-', '\u2013', '\u2014', '\u00b7', '/'];

    /// <summary>"#42 Title": the card's issue number or key, then its title without a repeat of it; the title alone for a card with no issue.</summary>
    /// <param name="issueKey">The card's issue key, such as "GH-42"; null or empty when it has none.</param>
    /// <param name="title">The card's title.</param>
    /// <returns>The name.</returns>
    public static string Numbered(string? issueKey, string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (string.IsNullOrWhiteSpace(issueKey))
        {
            return title;
        }

        var tag = Tag(issueKey);
        var close = title.StartsWith('[') ? title.IndexOf(']', StringComparison.Ordinal) : -1;
        var (lead, body) = close > 1 && close + 1 < title.Length ? (title[..(close + 1)] + " ", title[(close + 1)..].TrimStart()) : (string.Empty, title);
        var rest = Without(body, issueKey) ?? Without(body, tag);
        var said = rest is null ? title : lead + rest;
        return said.Length == 0 ? tag : tag + " " + said;
    }

    // why: the board draws a GitHub issue's 'GH-42' as '#42'
    private static string Tag(string key) => key.StartsWith("GH-", StringComparison.OrdinalIgnoreCase) && key.Length > 3 ? "#" + key[3..] : key;

    // The text after the number it starts with, empty when it is only the number; null when it doesn't start with it.
    private static string? Without(string body, string number) =>
        body.StartsWith(number, StringComparison.OrdinalIgnoreCase) && (body.Length == number.Length || !char.IsLetterOrDigit(body[number.Length]))
            ? body[number.Length..].TrimStart(_joiners)
            : null;
}
