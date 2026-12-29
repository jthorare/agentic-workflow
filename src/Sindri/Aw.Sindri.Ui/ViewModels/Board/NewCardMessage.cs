using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>What the add box makes of a message: the first line is the card's title, the rest its notes (issue 6774). Of a text that begins with an issue link only the link is the title, because the server makes the issue's card of a bare link (issue 7036). A link with a query or a comment anchor stays whole in the notes, because it names the comment (issue 7070).</summary>
/// <param name="Title">The title; empty when the message holds no text.</param>
/// <param name="Notes">The notes, or null when the title says it all.</param>
internal sealed record NewCardMessage(string Title, string? Notes)
{
    // why: the links the server reads as an issue (PastedIssue.KeyOf), alone or with a space after them; no clock (#5671)
    private static readonly Regex _issueLink = new(
        @"^(?<link>https://github\.com/(?<repo>[\w.-]+/[\w.-]+)/issues/\d{1,9}/?|https://linear\.app/[\w-]+/issue/[A-Za-z][A-Za-z0-9]{1,9}-\d{1,9}(/[^\s?#]*)?)(?<place>[?#]\S*)?(\s|$)",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking,
        Regex.InfiniteMatchTimeout);

    // why: the server's limits for a title and for notes
    private const int MaxTitle = 300;

    /// <summary>The most characters a card's notes hold.</summary>
    internal const int MaxNotes = 8_000;

    /// <summary>True when the notes are more than a card holds.</summary>
    public bool TooLong => Notes?.Length > MaxNotes;

    /// <summary>Splits <paramref name="draft"/>.</summary>
    /// <param name="draft">The text of the add box.</param>
    /// <param name="repo">The board's repository ('owner/name'), or null. A GitHub link to another one is a plain title, as on the server.</param>
    /// <returns>The title and the notes.</returns>
    internal static NewCardMessage Of(string? draft, string? repo)
    {
        var message = UntrustedText.Block((draft ?? string.Empty).ReplaceLineEndings("\n")).Trim();
        if (OfIssue(message, repo) is { } issue)
        {
            return issue;
        }

        var end = message.IndexOf('\n', StringComparison.Ordinal);
        var first = BoardText.Clean(end < 0 ? message : message[..end]);
        var rest = end < 0 ? string.Empty : message[(end + 1)..].Trim();
        if (first.Length <= MaxTitle)
        {
            return new(first, rest.Length > 0 ? rest : null);
        }

        var word = first.LastIndexOf(' ', MaxTitle);
        return new(first[..(word > 0 ? word : MaxTitle)], message);
    }

    /// <summary>Whether <paramref name="title"/> is nothing but the link of an issue the server makes a card of.</summary>
    /// <param name="title">The title.</param>
    /// <param name="repo">The board's repository ('owner/name'), or null.</param>
    /// <returns>True for such a link.</returns>
    internal static bool IsIssueLink(string title, string? repo) => OfIssue(title, repo) is not null;

    // an issue's bare link as the title and what follows it, as it was typed, as the notes; null for any other text
    private static NewCardMessage? OfIssue(string message, string? repo)
    {
        var link = _issueLink.Match(message);
        if (!link.Success || (link.Groups["repo"] is { Success: true } named && !string.Equals(named.Value, repo, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var notes = link.Groups["place"].Success ? message : message[link.Length..].Trim();
        return new(link.Groups["link"].Value, notes.Length > 0 ? notes : null);
    }
}
