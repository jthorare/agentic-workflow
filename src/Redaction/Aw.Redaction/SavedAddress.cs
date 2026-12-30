using System.Text;

namespace Aw.Redaction;

// An address, a query and a form: every name stays, and a secret value goes.
internal static class SavedAddress
{
    public static string Url(IRedactor redactor, string url, Func<string, string> clean)
    {
        var (rest, fragment) = Cut(url, '#');
        var (path, query) = Cut(rest, '?');
        var all = new StringBuilder(clean(path));
        if (query is not null)
        {
            _ = all.Append('?').Append(Pairs(redactor, query, clean));
        }

        if (fragment is not null)
        {
            _ = all.Append('#').Append(Fragment(redactor, fragment, clean));
        }

        return all.ToString();
    }

    private static string Fragment(IRedactor redactor, string fragment, Func<string, string> clean)
    {
        var (route, query) = Cut(fragment, '?');
        // A question mark after the first assignment belongs to a fragment value, as in #code=abc?def.
        return query is null || route.Contains('=', StringComparison.Ordinal)
            ? Pairs(redactor, fragment, clean)
            : clean(route) + "?" + Pairs(redactor, query, clean);
    }

    public static string Pairs(IRedactor redactor, string pairs, Func<string, string> clean) =>
        string.Join('&', pairs.Split('&').Select(pair => One(redactor, pair, clean)));

    private static string One(IRedactor redactor, string pair, Func<string, string> clean)
    {
        var (name, value) = Cut(pair, '=');
        if (value is null)
        {
            return clean(name);
        }

        if (value.Length == 0)
        {
            return clean(name) + "=";
        }

        if (SavedNames.IsSecretInQuery(redactor, Uri.UnescapeDataString(name)))
        {
            return clean(name) + "=" + ScrubResult.SecretFieldText;
        }

        // why: a secret can hide behind %70 and the like, so the value is judged as the server reads it
        var read = Uri.UnescapeDataString(value);
        var cleaned = clean(read);
        return clean(name) + "=" + (string.Equals(cleaned, read, StringComparison.Ordinal) ? value : cleaned);
    }

    private static (string Before, string? After) Cut(string text, char at)
    {
        var index = text.IndexOf(at, StringComparison.Ordinal);
        return index < 0 ? (text, null) : (text[..index], text[(index + 1)..]);
    }
}
