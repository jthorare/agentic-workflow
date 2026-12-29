using System.Text.RegularExpressions;
using Aw.Context.Core.Linear;

namespace Aw.Sindri.Features.Search;

/// <summary>
/// What was typed, read the way the palette reads it (issue 6088): a pasted web address finds by the link alone; anything else by number or key, or by words of
/// the title, whatever the case and the spaces. A grade says how sure the match is, lower first; null is no match.
/// </summary>
internal sealed partial class SearchWords
{
    // why: fewer letters would list half of everything
    private const int FewestLetters = 3;

    private readonly string _text;
    private readonly string _path;

    private SearchWords(string text)
    {
        _text = text;
        IsLink = text.StartsWith("https://", StringComparison.Ordinal) || text.StartsWith("http://", StringComparison.Ordinal);
        _path = text.Split('?', '#')[0].TrimEnd('/') + "/";
    }

    /// <summary>True for a pasted web address.</summary>
    private bool IsLink { get; }

    /// <summary>The issue key it names, typed or in a pasted link; null when it names none.</summary>
    internal string? Key
    {
        get
        {
            var found = IsLink ? LinkedKey().Match(_path) : TypedKey().Match(_text);
            return found.Success && LinearIssueKey.Parse(found.Groups["key"].Value) is { IsSuccess: true } key ? key.Value.ToString() : null;
        }
    }

    /// <summary>The words of <paramref name="query"/>, or null when there is too little to go by.</summary>
    /// <param name="query">What was typed.</param>
    /// <returns>The words.</returns>
    internal static SearchWords? Of(string? query)
    {
        var text = string.Concat((query ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        return text.Length >= FewestLetters || text.Any(char.IsAsciiDigit) ? new SearchWords(text) : null;
    }

    /// <summary>How well a pull request matches.</summary>
    /// <param name="pull">The pull request.</param>
    /// <returns>0 its link or number, 1 part of its number, 2 words of its title; null for no match.</returns>
    internal int? Grade(SearchPullView pull)
    {
        if (IsLink)
        {
            return pull.Url is { } url && (Under(url) || Under(url.Replace("/pull/", "/issues/", StringComparison.Ordinal))) ? 0 : null;
        }

        var number = pull.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var full = pull.Repo + "#" + number;
        var exact = string.Equals(_text.TrimStart('#'), number, StringComparison.Ordinal) || string.Equals(_text, full, StringComparison.OrdinalIgnoreCase);
        return exact ? 0 : Numbered(full) ? 1 : Titled(pull.Title) ? 2 : null;
    }

    /// <summary>How well an issue matches.</summary>
    /// <param name="issue">The issue.</param>
    /// <returns>0 its link or key, 1 part of its key, 2 words of its title; null for no match.</returns>
    internal int? Grade(SearchIssueView issue)
    {
        var exact = string.Equals(Key, issue.Key, StringComparison.OrdinalIgnoreCase);
        if (IsLink)
        {
            return exact ? 0 : null;
        }

        return exact ? 0 : Numbered(issue.Key) ? 1 : Titled(issue.Title) ? 2 : null;
    }

    // why: GitHub numbers issues and pull requests in one row and sends '/issues/<n>' on to the pull request, so that link names it too
    private bool Under(string page) => _path.StartsWith(page.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase);

    private bool Numbered(string tag) => _text.Any(char.IsAsciiDigit) && tag.Contains(_text, StringComparison.OrdinalIgnoreCase);

    private bool Titled(string title) =>
        _text.Length >= FewestLetters
        && string.Concat(title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Contains(_text, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex("^(?<key>[a-z][a-z0-9]*-[0-9]+)$", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex TypedKey();

    [GeneratedRegex("/issue/(?<key>[a-z][a-z0-9]*-[0-9]+)/", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 100)]
    private static partial Regex LinkedKey();
}
