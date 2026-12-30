using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Redaction;

// The secret values that free text writes next to their name: "password: x", "Cookie: a=1; b=2", "?code=x", "user:password@host".
internal static partial class SavedPairs
{
    public static string TakeOut(IRedactor redactor, string text)
    {
        var clean = SignIn.Replace(text, ScrubResult.SecretFieldText);
        clean = WholeLine.Replace(clean, ScrubResult.SecretFieldText);
        clean = Query.Replace(clean, m => SavedNames.IsSecretInQuery(redactor, Uri.UnescapeDataString(m.Groups["name"].Value)) ? ScrubResult.SecretFieldText : m.Value);
        return Named(redactor, clean);
    }

    // why: a match takes the name only and looks ahead at the value, so "error: password=x" is still read at "password"
    private static string Named(IRedactor redactor, string text)
    {
        var clean = new StringBuilder(text.Length);
        var done = 0;
        foreach (Match match in Pair.Matches(text))
        {
            var value = match.Groups["value"];
            var name = match.Groups["name"];
            if (value.Index >= done && !IsDiagnostic(text, name, value) && SavedNames.IsSecret(redactor, name.Value))
            {
                _ = clean.Append(text, done, value.Index - done).Append(ScrubResult.SecretFieldText);
                done = value.Index + value.Length;
            }
        }

        return clean.Append(text, done, text.Length - done).ToString();
    }

    // Only a colon in plain text introduces a source position or an exception message.
    private static bool IsDiagnostic(string text, Group name, Group value)
    {
        if (text[name.Index + name.Length] != ':')
        {
            return false;
        }

        var label = name.ValueSpan;
        return label.EndsWith("Exception", StringComparison.Ordinal) || label.EndsWith("Error", StringComparison.Ordinal)
            || (label.EndsWith(".cs", StringComparison.Ordinal) && !value.ValueSpan.ContainsAnyExceptInRange('0', '9'));
    }

    // The user and password in front of a host.
    [GeneratedRegex("(?<=://)[^/?#\\s\"']{1,512}(?=@)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SignIn { get; }

    // A header whose value holds spaces and further pairs, so all of the line goes.
    [GeneratedRegex("(?<=(?<![A-Za-z0-9_])(?:authorization|cookie)[ \\t]*:[ \\t]*)(?![ \\t\"'])[^\\r\\n]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WholeLine { get; }

    // A value of a query or a fragment, inside a line of text.
    [GeneratedRegex("(?<=[?&#](?<name>[^=&#?\\s\"']{1,128})=)(?!\\[REDACTED:)[^&#\\s\"']+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Query { get; }

    // name = value and "name": "value". The value is a quoted text or a run without a space; a placeholder stays.
    [GeneratedRegex("(?<![A-Za-z0-9_.-])(?<name>[A-Za-z0-9_.-]{1,128})[\"']?[ \\t]*[:=][ \\t]*(?![ \\t]|\\[REDACTED:)(?=(?<value>\"(?:[^\"\\\\\\r\\n]|\\\\.)*\"?|'(?:\\\\.|[^'\\\\\\r\\n])*'?|[^\\s\"'&;,)}\\]]+))", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Pair { get; }
}
