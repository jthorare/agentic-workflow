using System.Globalization;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>What VoiceOver says of new messages of the other side of a chat.</summary>
internal static partial class ChatNews
{
    private const int Longest = 200;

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
                (fenced, code) = (!fenced, true);
            }
            else if (!fenced && Marks.Replace(line, string.Empty) is { Length: > 0 } words)
            {
                return Cut(words);
            }
        }

        return code ? "a piece of code" : string.Empty;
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
}
