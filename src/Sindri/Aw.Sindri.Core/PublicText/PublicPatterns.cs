using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.PublicText;

/// <summary>Rule 3's patterns: what a public text must not hold unless main already publishes it.</summary>
internal static partial class PublicPatterns
{
    internal const string TicketKey = "ticket key";

    /// <summary>Every match in a line, without the board and template places.</summary>
    internal static IEnumerable<(string What, string Value)> In(string line)
    {
        var text = PlaceholderPattern.Replace(line, " ");
        foreach (var (what, pattern) in new (string, Regex)[]
        {
            ("link", LinkPattern), ("mail address", MailPattern), (TicketKey, TicketPattern), ("id", IdPattern), ("@name", HandlePattern), ("absolute path", AbsolutePathPattern), ("host name", HostNamePattern), ("address", AddressPattern),
        })
        {
            foreach (Match match in pattern.Matches(text))
            {
                var value = match.Value.TrimEnd('.', ',', ';', ':');
                yield return (what, value);

                // why: a link or a mail address holds its host, which must not be reported twice
                text = string.Concat(text.AsSpan(0, match.Index), new string(' ', match.Length), text.AsSpan(match.Index + match.Length));
            }
        }
    }

    internal static string Prefix(string ticket) => ticket[..ticket.LastIndexOf('-')];

    [GeneratedRegex(@"@(?:board\.[a-z][a-z0-9.-]*|machine-timezone)@", RegexOptions.None, 5000)]
    private static partial Regex PlaceholderPattern { get; }

    [GeneratedRegex(@"\b(?:[a-zA-Z][a-zA-Z0-9+.-]*://|git@)[^\s""'`<>()\[\]{}]+", RegexOptions.None, 5000)]
    private static partial Regex LinkPattern { get; }

    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}", RegexOptions.None, 5000)]
    private static partial Regex MailPattern { get; }

    [GeneratedRegex(@"(?<![A-Za-z0-9_])[A-Z][A-Z0-9]{1,9}-[0-9]+(?![A-Za-z0-9])", RegexOptions.None, 5000)]
    private static partial Regex TicketPattern { get; }

    [GeneratedRegex(
        @"(?<![A-Za-z0-9])(?:[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}|(?<!sha256:)(?<!sha512:)[0-9a-f]{24,}|[CUTWDGB](?=[A-Z]*[0-9])[A-Z0-9]{8,11}|[a-z]{2,5}_(?=[A-Za-z]*[0-9])[0-9A-Za-z]{16,})(?![A-Za-z0-9])",
        RegexOptions.None, 5000)]
    private static partial Regex IdPattern { get; }

    [GeneratedRegex(@"(?<![A-Za-z0-9_.@/$\\-])@[A-Za-z][A-Za-z0-9-]{1,38}(?![A-Za-z0-9_@(])", RegexOptions.None, 5000)]
    private static partial Regex HandlePattern { get; }

    [GeneratedRegex(@"(?<![A-Za-z0-9_.])(?:(?:/(?:Users|home|opt|var|private|Volumes|etc|srv|mnt|root)|~)/[^\s""'`<>()\[\]{}]*|[A-Za-z]:\\[^\s""'`]+)", RegexOptions.None, 5000)]
    private static partial Regex AbsolutePathPattern { get; }

    [GeneratedRegex(@"(?<![A-Za-z0-9_.-])(?:[a-z0-9-]+\.)+(?:com|io|net|org|dev|ai|app|co|internal|local|corp|lan|cloud|health)(?![A-Za-z0-9_-]|\.[A-Za-z0-9])", RegexOptions.None, 5000)]
    private static partial Regex HostNamePattern { get; }

    [GeneratedRegex(@"(?<![0-9.])(?!127\.|0\.0\.0\.0)(?:[0-9]{1,3}\.){3}[0-9]{1,3}(?![0-9.])", RegexOptions.None, 5000)]
    private static partial Regex AddressPattern { get; }
}
