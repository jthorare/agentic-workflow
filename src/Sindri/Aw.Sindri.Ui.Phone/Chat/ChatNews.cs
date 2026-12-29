using System.Globalization;

namespace Aw.Sindri.Ui.Phone.Chat;

/// <summary>What VoiceOver says of new messages of the other side of a chat.</summary>
internal static class ChatNews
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

    private static string FirstSentence(string text)
    {
        var line = text.AsSpan().Trim();
        var end = line.IndexOf('\n');
        line = end < 0 ? line : line[..end].TrimEnd();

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
}
