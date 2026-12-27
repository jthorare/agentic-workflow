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
    private const int Joiner = 0x200D;
    private const int MaxIndent = 16;

    // NonBacktracking with no clock (#5671)
    private static Regex OnGitHub { get; } = new(
        @"^(?<repo>[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)#(?<number>[0-9]{1,9})$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.NonBacktracking,
        Regex.InfiniteMatchTimeout);

    /// <summary>
    /// The text without ANSI escape sequences, control characters and Unicode format characters (direction controls, zero-width characters, tag characters); runs of white space
    /// become one space. The zero-width joiner stays, because a joined emoji needs it.
    /// </summary>
    /// <param name="text">The text as served.</param>
    /// <returns>The text to draw; empty for null and for text with nothing visible in it.</returns>
    internal static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        // Normalize standalone control-whitespace (\r, \v, \f, NEL) to \n before UntrustedText.Block so they collapse to spaces instead of being dropped.
        var normalized = text.Replace('\r', '\n').Replace('\v', '\n').Replace('\f', '\n').Replace('\u0085', '\n');
        var plain = UntrustedText.Block(normalized);
        var kept = new StringBuilder(plain.Length);
        var (space, visible) = (false, false);
        for (var i = 0; i < plain.Length; i++)
        {
            _ = Rune.DecodeFromUtf16(plain.AsSpan(i), out var rune, out var length);   // half a surrogate pair reads as U+FFFD
            i += length - 1;
            if (Rune.IsWhiteSpace(rune))
            {
                space = kept.Length > 0;
                continue;
            }

            if (IsHidden(rune))
            {
                continue;
            }

            _ = kept.Append(space ? " " : string.Empty).Append(rune.ToString());
            visible |= rune.Value != Joiner;
            space = false;
        }

        return visible ? kept.ToString() : string.Empty;
    }

    /// <summary>
    /// <see cref="Clean"/> for text of several lines, such as a question that holds a whole plan: each line is cleaned on its own and keeps its leading spaces (at most sixteen, so none can push the text out of sight), and empty lines in a row become one.
    /// </summary>
    /// <param name="text">The text as served.</param>
    /// <returns>The text to draw; empty for null and for text with nothing visible in it.</returns>
    internal static string CleanLines(string? text)
    {
        var lines = new List<string>();
        foreach (var line in (text ?? string.Empty).ReplaceLineEndings("\n").Split('\n'))
        {
            var clean = Clean(line);
            if (clean.Length > 0)
            {
                lines.Add(new string(' ', Math.Min(line.Length - line.TrimStart(' ').Length, MaxIndent)) + clean);
            }
            else if (lines is [.., { Length: > 0 }])
            {
                lines.Add(string.Empty);
            }
        }

        return string.Join('\n', lines).TrimEnd('\n');
    }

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

    // A control character, or a format character (category Cf) other than the joiner: none of them draws anything, and some reorder or hide what is drawn.
    private static bool IsHidden(Rune rune) => Rune.IsControl(rune) || (rune.Value != Joiner && Rune.GetUnicodeCategory(rune) == UnicodeCategory.Format);

    /// <summary>A refusal of the card's seat as one line: what happened, then what to do.</summary>
    internal static string Refusal(CardSeatRefusalView refusal) => $"{RefusalReason(refusal)} {Clean(refusal.Fix)}".TrimEnd();

    /// <summary>What happened, without what to do.</summary>
    internal static string RefusalReason(CardSeatRefusalView refusal) => Clean(refusal.Detail) is { Length: > 0 } detail ? detail : Labels.RailAgentElsewhere;
}
