using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>What VoiceOver says of new messages of the other side of a chat.</summary>
internal static partial class ChatNews
{
    private const int Longest = 200;

    // why: a pattern takes the square of a line's length, and only the start of it is ever said
    private const int Looked = 2000;

    private static readonly string[] _ends = [". ", "! ", "? "];

    /// <summary>The words for what came.</summary>
    /// <param name="name">What the other side is called.</param>
    /// <param name="news">The new messages, oldest first; at least one.</param>
    /// <param name="inView">Whether the end of the chat is on the screen.</param>
    /// <returns>The words.</returns>
    internal static string Words(string name, IReadOnlyList<string> news, bool inView)
    {
        if (!inView)
        {
            return "New message";
        }

        var first = FirstSentence(news[^1]);
        return news.Count == 1
            ? $"{name} says: {first}"
            : string.Create(CultureInfo.InvariantCulture, $"{news.Count} new messages. {first}");
    }

    // why: a list's number would end the sentence, and a code fence is no words
    private static string FirstSentence(string text)
    {
        var (fenced, code) = (false, false);
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                // why: a fence that closes on its own line opens nothing
                (fenced, code) = (!fenced && !line[3..].Contains(line[..3], StringComparison.Ordinal), true);
            }
            else if (!fenced && Spoken(line) is { Length: > 0 } words)
            {
                return Cut(words);
            }
        }

        return code ? "a piece of code" : string.Empty;
    }

    // why: an address is read out sign by sign, and a mark after a sentence's end would hide the end
    private static string Spoken(string line)
    {
        line = line.Length > Looked ? line[..Looked] : line;
        var words = Links.Replace(Marks.Replace(line, string.Empty), "${words}");
        return Bold.Replace(Addresses.Replace(words, "a link"), "${words}");
    }

    private static string Cut(string words)
    {
        var line = words.AsSpan();

        // why: a mark at the very end ends the sentence without a space, and needs no cut
        foreach (var mark in _ends)
        {
            var at = line.IndexOf(mark, StringComparison.Ordinal);
            line = at < 0 ? line : line[..(at + 1)];
        }

        if (line.Length > Longest)
        {
            line = line[..(char.IsHighSurrogate(line[Longest - 1]) ? Longest - 1 : Longest)];
        }

        return line.ToString();
    }

    // what starts a heading, a quote or a line of a list
    [GeneratedRegex(@"^(?:(?:#{1,6}|>|[-*+]|[0-9]{1,3}[.)])(?:\s+|$))+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Marks { get; }

    // a Markdown link or picture
    [GeneratedRegex(@"!?\[(?<words>[^\[\]]*)\]\((?:[^()]|\([^()]*\))*\)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Links { get; }

    // an address on its own; the marks that end a sentence are not part of it
    [GeneratedRegex(@"<?https?://(?:\([^\s()<>]*\)|[^\s()<>])+(?<![.,;:!?*_'""\]`])>?", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Addresses { get; }

    // words in bold; a path such as src/**/a is none
    [GeneratedRegex(@"(?<![\w/])(?<mark>\*\*|__)(?=\S)(?<words>.+?)(?<=\S)\k<mark>(?![\w/])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Bold { get; }
}
