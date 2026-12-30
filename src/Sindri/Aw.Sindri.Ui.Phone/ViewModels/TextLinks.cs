using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The web pages a text names. The chat's messages and a card's notes share it.</summary>
internal static partial class TextLinks
{
    // more buttons than this would bury the message
    private const int MostLinks = 3;

    /// <summary>
    /// The links a message names: https pages, and the files and web addresses of the computer. Each says what it opens, a pull request by its number, a file by its
    /// name and any other page by its host; where two would read the same, they show their addresses. A screen reader gets the address.
    /// </summary>
    /// <param name="text">The message.</param>
    /// <param name="includeComputer">Only chat offers files and local servers for copying.</param>
    /// <returns>At most three links.</returns>
    internal static IReadOnlyList<CardLink> LinksIn(string text, bool includeComputer)
    {
        Uri[] pages =
        [
            .. Links.Matches(text).Select(static m => m.Value.TrimEnd('.', ',', ';', ':', '!', '?'))
                .Distinct(StringComparer.Ordinal)
                .Select(static found => Uri.TryCreate(found, UriKind.Absolute, out var page) && IsLink(page) ? page : null)
                .OfType<Uri>()
                .Where(page => includeComputer || string.Equals(page.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
                .OrderBy(static p => CardLink.IsOnComputer(p))   // why: what the phone can open is not pushed out by files
                .Take(MostLinks),
        ];
        var words = Array.ConvertAll(pages, Opens);
        return [.. pages.Select((page, i) => new CardLink(words.Where(w => string.Equals(w, words[i], StringComparison.Ordinal)).Skip(1).Any() ? CardLink.Plain(page) : words[i], page))];
    }

    // why: a plain page of the web stays text; a file and the computer's own server are links only to say where they open
    private static bool IsLink(Uri page) => page.UserInfo.Length == 0 && (string.Equals(page.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || CardLink.IsOnComputer(page));

    // why: only github.com's own pull request pages are named by their number; anywhere else a path can say anything
    private static string Opens(Uri page) =>
        page.IsFile ? "Open " + (page.Segments[^1].TrimEnd('/') is { Length: > 0 } name ? name : "file")
        : string.Equals(page.IdnHost, "github.com", StringComparison.Ordinal) && page.IsDefaultPort && PullRequest.Match(page.AbsolutePath) is { Success: true } pull
            ? "Open pull request " + pull.Groups["number"].Value
            : "Open " + CardLink.Host(page);

    [GeneratedRegex("""(?<![A-Za-z])(?:https?|file)://[^\s<>"'`()\[\]{}|\\]+""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Links { get; }

    [GeneratedRegex("^/[^/]+/[^/]+/pull/(?<number>[0-9]+)(?:/|$)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullRequest { get; }
}
