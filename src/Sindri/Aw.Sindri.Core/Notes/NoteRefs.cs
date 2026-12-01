using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Notes;

/// <summary>Finds the PRs and issues a note mentions (notes page spec §4.7), the part that needs no store: the app draws each as a chip with its live state.</summary>
public static partial class NoteRefs
{
    /// <summary>Finds every reference, in text order.</summary>
    /// <param name="text">The note's Markdown.</param>
    /// <param name="defaultRepo">"owner/repo" that a bare "#12" means, or null to skip bare numbers.</param>
    /// <returns>
    /// GitHub /pull/ and /issues/ URLs (a trailing /files or #anchor is part of the span), "owner/repo#12", "#12" with a default repo, Linear keys and linear.app issue URLs.
    /// Code fences, inline code and the inside of a [[link]] are skipped.
    /// </returns>
    public static IReadOnlyList<NoteRef> Parse(string text, string? defaultRepo = null)
    {
        var skipped = SkippedChars(text);
        var refs = new List<NoteRef>();
        foreach (var m in Reference.Matches(text).Cast<Match>().Where(x => !skipped[x.Index]))
        {
            if (From(m, defaultRepo) is { } found)
            {
                refs.Add(found);
            }
        }

        return refs;
    }

    /// <summary>Swaps the text of one line for a reference, keeping its indent, list marker and task box.</summary>
    /// <param name="text">The note's Markdown.</param>
    /// <param name="lineIndex">The 0-based line, lines split on "\n".</param>
    /// <param name="newRef">What the line becomes, for example "ENG-45"; one line, not blank.</param>
    /// <returns>The new text, or null when the line does not exist or <paramref name="newRef"/> is blank or has a line break.</returns>
    public static string? ReplaceLine(string text, int lineIndex, string newRef)
    {
        if (lineIndex < 0 || string.IsNullOrWhiteSpace(newRef) || newRef.AsSpan().ContainsAny('\n', '\r'))
        {
            return null;
        }

        var start = 0;
        for (var i = 0; i < lineIndex; i++)
        {
            var newline = text.IndexOf('\n', start);
            if (newline < 0)
            {
                return null;
            }

            start = newline + 1;
        }

        var end = text.IndexOf('\n', start) is var n and >= 0 ? n : text.Length;
        var cr = end > start && text[end - 1] == '\r' ? 1 : 0;   // a CRLF note keeps its line ending
        var prefix = Prefix.Match(text[start..(end - cr)]).Value;
        return string.Concat(text.AsSpan(0, start), prefix, newRef.Trim(), text.AsSpan(end - cr));
    }

    // Words that look like a Linear key (letters, dash, digits) and are not one.
    private static readonly HashSet<string> _notKeys = new(["UTF", "SHA", "ISO", "RFC", "MD", "AES"], StringComparer.Ordinal);

    private static NoteRef? From(Match m, string? defaultRepo) =>
        m.Groups["gh"].Success ? FromUrl(m)
        : m.Groups["lu"].Success ? new NoteRef(NoteRefKind.Linear, repo: null, number: 0, key: m.Groups["luk"].Value, m.Index, m.Length)
        : m.Groups["or"].Success ? Github(NoteRefKind.GitHubItem, m.Groups["or"].Value, m.Groups["orn"].Value, m)
        : m.Groups["lk"].Success ? FromKey(m)
        : defaultRepo is null ? null : Github(NoteRefKind.GitHubItem, defaultRepo, m.Groups["bn"].Value, m);

    private static NoteRef? FromUrl(Match m) =>
        Github(m.Groups["k"].Value == "pull" ? NoteRefKind.GitHubPullRequest : NoteRefKind.GitHubIssue, m.Groups["o"].Value + "/" + m.Groups["r"].Value, m.Groups["n"].Value, m);

    private static NoteRef? FromKey(Match m)
    {
        var key = m.Groups["lk"].Value;
        return _notKeys.Contains(key[..key.IndexOf('-', StringComparison.Ordinal)]) ? null : new NoteRef(NoteRefKind.Linear, repo: null, number: 0, key: key, m.Index, m.Length);
    }

    private static NoteRef? Github(NoteRefKind kind, string repo, string number, Match m) =>
        int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? new NoteRef(kind, repo, n, key: null, m.Index, m.Length) : null;

    // Characters a reference may not start in: code fences, inline code and [[wiki links]].
    private static bool[] SkippedChars(string text)
    {
        var skipped = new bool[text.Length];
        var fenced = false;
        for (var start = 0; start < text.Length;)
        {
            var end = text.IndexOf('\n', start) is var n and >= 0 ? n : text.Length;
            var trimmed = text.AsSpan(start, end - start).TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                Array.Fill(skipped, value: true, startIndex: start, count: end - start);
            }
            else if (fenced)
            {
                Array.Fill(skipped, value: true, startIndex: start, count: end - start);
            }
            else
            {
                SkipInline(text, skipped, start, end);
            }

            start = end + 1;
        }

        return skipped;
    }

    private static void SkipInline(string text, bool[] skipped, int start, int end)
    {
        for (var i = start; i < end;)
        {
            var length = text[i] == '`' ? Backticks(text, i, end) : text[i] == '[' && i + 1 < end && text[i + 1] == '[' ? Wiki(text, i, end) : 0;
            if (length > 0)
            {
                Array.Fill(skipped, value: true, startIndex: i, count: length);
            }

            i += Math.Max(length, 1);
        }
    }

    // the length of a `code` span starting at i, or 0 when the run is not closed on the line
    private static int Backticks(string text, int i, int end)
    {
        var open = 0;
        while (i + open < end && text[i + open] == '`')
        {
            open++;
        }

        var close = text.IndexOf(new string('`', open), i + open, end - i - open, StringComparison.Ordinal);
        return close < 0 ? 0 : close - i + open;
    }

    // the length of a [[link]] starting at i, or 0 when it is not closed on the line
    private static int Wiki(string text, int i, int end)
    {
        var close = text.IndexOf("]]", i + 2, end - i - 2, StringComparison.Ordinal);
        return close < 0 ? 0 : close + 2 - i;
    }

    [GeneratedRegex(
        @"(?<gh>https?://github\.com/(?<o>[\w.-]+)/(?<r>[\w.-]+)/(?<k>pull|issues)/(?<n>\d+)(?:/files)?(?:#[\w-]*)?)"
        + @"|(?<lu>https?://linear\.app/[\w-]+/issue/(?<luk>[A-Z][A-Z0-9]{1,9}-\d+)(?:/[\w-]+)?)"
        + @"|(?<![\w/#.-])(?<or>[\w.-]+/[\w.-]+)#(?<orn>\d+)(?!\w)"
        + @"|(?<![\w/-])(?<lk>[A-Z][A-Z0-9]{1,9}-\d+)(?![\w-])"
        + @"|(?<![\w/#&])#(?<bn>\d+)(?!\w)",
        RegexOptions.ExplicitCapture,
        matchTimeoutMilliseconds: 1000)]
    private static partial Regex Reference { get; }

    [GeneratedRegex(@"^[ \t]*(?:(?:[-*+]|\d+[.)])[ \t]+(?:\[[ xX]\][ \t]+)?)?", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Prefix { get; }
}
