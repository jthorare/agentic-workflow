namespace Aw.Redaction;

// One header. A header that isn't known to be harmless loses its value: an app can carry a sign-in in a header of its own.
internal static class SavedHeader
{
    private static readonly HashSet<string> _harmless = new(StringComparer.OrdinalIgnoreCase)
    {
        "accept", "accept-encoding", "accept-language", "cache-control", "connection", "content-encoding", "content-length", "content-type",
        "date", "host", "server", "status", "user-agent", "vary",
    };

    private static readonly HashSet<string> _addresses = new(StringComparer.OrdinalIgnoreCase) { "location", "origin", "referer" };

    // What a cookie says about itself after its first pair.
    private static readonly HashSet<string> _cookieSettings = new(StringComparer.OrdinalIgnoreCase)
    {
        "domain", "expires", "httponly", "max-age", "partitioned", "path", "priority", "samesite", "secure",
    };

    public static string Value(IRedactor redactor, string name, string value, Func<string, string> clean)
    {
        if (_harmless.Contains(name))
        {
            return clean(value);
        }

        if (_addresses.Contains(name))
        {
            return SavedAddress.Url(redactor, value, clean);
        }

        var isSet = string.Equals(name, "set-cookie", StringComparison.OrdinalIgnoreCase);
        return isSet || string.Equals(name, "cookie", StringComparison.OrdinalIgnoreCase) ? Cookies(value, isSet, clean) : ScrubResult.SecretFieldText;
    }

    private static string Cookies(string value, bool isSet, Func<string, string> clean) =>
        string.Join("; ", value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select((part, index) => Cookie(part, isSet && index > 0, clean)));

    private static string Cookie(string part, bool isSetting, Func<string, string> clean)
    {
        var at = part.IndexOf('=', StringComparison.Ordinal);
        var name = at < 0 ? part : part[..at];
        if (isSetting && _cookieSettings.Contains(name))
        {
            return clean(part);
        }

        return at < 0 ? ScrubResult.SecretFieldText : clean(name) + "=" + ScrubResult.SecretFieldText;
    }
}
