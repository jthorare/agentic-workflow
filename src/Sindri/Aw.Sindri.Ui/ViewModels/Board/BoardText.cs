using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>
/// What the board does to text and links it did not write (boards spec D14): a PR's title and author come from GitHub, so a title is drawn without
/// terminal escape sequences, control characters, direction overrides (which could reorder what the owner reads) or other invisible characters, and a link is opened only when it is https.
/// </summary>
internal static class BoardText
{
    // NonBacktracking with no clock (#5671)
    private static Regex OnGitHub { get; } = new(
        @"^(?<repo>[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)#(?<number>[0-9]{1,9})$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking,
        Regex.InfiniteMatchTimeout);

    /// <summary>The text as the app may draw it (<see cref="VisibleText.Clean"/>).</summary>
    /// <param name="text">The text as served.</param>
    /// <returns>The text to draw; empty for null and for text with nothing visible in it.</returns>
    internal static string Clean(string? text) => VisibleText.Clean(text);

    /// <summary>A board's icon as the app may draw it: <see cref="Clean"/>, except that a flag keeps the tag characters that spell it (England's).</summary>
    /// <param name="icon">The icon as served or typed.</param>
    /// <returns>The icon to draw; empty for null.</returns>
    internal static string CleanIcon(string? icon)
    {
        var kept = new StringBuilder();
        var elements = StringInfo.GetTextElementEnumerator((icon ?? string.Empty).Trim());
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            _ = kept.Append(IsTagFlag(element) ? element : Clean(element));
        }

        return kept.ToString();
    }

    private static bool IsTagFlag(string element) =>
        element.StartsWith("\U0001F3F4", StringComparison.Ordinal) && element.EnumerateRunes().Skip(1).All(static r => r.Value is >= 0xE0020 and <= 0xE007F);

    /// <summary>Text of several lines as the app may draw it (<see cref="VisibleText.CleanLines"/>).</summary>
    /// <param name="text">The text as served.</param>
    /// <returns>The text to draw; empty for null and for text with nothing visible in it.</returns>
    internal static string CleanLines(string? text) => VisibleText.CleanLines(text);

    /// <summary>The link as one the app may open: absolute and https.</summary>
    /// <param name="url">The link as served.</param>
    /// <returns>The link, or null when it is missing, relative or of any other scheme (http, file, javascript, a custom app scheme).</returns>
    internal static Uri? HttpsLink(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var link) && string.Equals(link.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && link.Host.Length > 0 ? link : null;

    /// <summary>The web page of a reference on GitHub. It comes from other people's data, so only the known form makes a link.</summary>
    /// <param name="reference">The reference ('owner/name#42'), or null.</param>
    /// <param name="kind">The page's part of the address: pull or issues.</param>
    /// <returns>The page, or null for anything else, such as a Linear key.</returns>
    internal static Uri? GitHubLink(string? reference, string kind) =>
        OnGitHub.Match(reference ?? string.Empty) is { Success: true } match
            ? HttpsLink($"https://github.com/{match.Groups["repo"].Value}/{kind}/{match.Groups["number"].Value}")
            : null;

    /// <summary>A refusal of the card's seat as one line: what happened, then what to do.</summary>
    internal static string Refusal(CardSeatRefusalView refusal) => $"{RefusalReason(refusal)} {Clean(refusal.Fix)}".TrimEnd();

    /// <summary>What happened, without what to do.</summary>
    internal static string RefusalReason(CardSeatRefusalView refusal) => Clean(refusal.Detail) is { Length: > 0 } detail ? detail : Labels.RailAgentElsewhere;
}
