using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The web pages a text names. The chat's messages and a card's notes share it.</summary>
internal static partial class TextLinks
{
    // more buttons than this would bury the message
    private const int MostLinks = 3;

    /// <summary>
    /// The web pages a message names, https only. Each says what it opens, a pull request by its number and any other page by its host; where two would read the same,
    /// they show their addresses. A screen reader gets the address.
    /// </summary>
    /// <param name="text">The message.</param>
    /// <returns>At most three links.</returns>
    internal static IReadOnlyList<CardLink> LinksIn(string text)
    {
        Uri[] pages =
        [
            .. Links.Matches(text).Select(static m => m.Value.TrimEnd('.', ',', ';', ':', '!', '?'))
                .Distinct(StringComparer.Ordinal)
                .Select(static found => Uri.TryCreate(found, UriKind.Absolute, out var page) && string.Equals(page.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) && page.UserInfo.Length == 0 ? page : null)
                .OfType<Uri>()
                .Take(MostLinks),
        ];
        var words = Array.ConvertAll(pages, Opens);
        return [.. pages.Select((page, i) => new CardLink(words.Where(w => string.Equals(w, words[i], StringComparison.Ordinal)).Skip(1).Any() ? CardLink.Plain(page) : words[i], page))];
    }

    // why: only github.com's own pull request pages are named by their number; anywhere else a path can say anything
    private static string Opens(Uri page) =>
        string.Equals(page.IdnHost, "github.com", StringComparison.Ordinal) && page.IsDefaultPort && PullRequest.Match(page.AbsolutePath) is { Success: true } pull
            ? "Open pull request " + pull.Groups["number"].Value
            : "Open " + CardLink.Host(page);

    [GeneratedRegex("""https://[^\s<>"'`()\[\]{}|\\]+""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Links { get; }

    [GeneratedRegex("^/[^/]+/[^/]+/pull/(?<number>[0-9]+)(?:/|$)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullRequest { get; }
}
