namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal static class HttpHeaderValidation
{
    private const string TokenSpecials = "!#$%&'*+-.^_`|~";

    internal static (string Method, string Target, string Version) ParseRequestLine(string line)
    {
        if (ContainsControlOrLineBreak(line) || !TrySplitThree(line, out var method, out var target, out var version))
        {
            throw new InvalidDataException("Malformed HTTP request line");
        }

        if (!IsToken(method) || !IsVisibleAscii(target) || !IsSupportedVersion(version))
        {
            throw new InvalidDataException("Invalid HTTP request line components");
        }

        return (method, target, version);
    }

    private static bool TrySplitThree(string line, out string firstPart, out string secondPart, out string thirdPart)
    {
        firstPart = secondPart = thirdPart = string.Empty;
        var first = line.IndexOf(' ', StringComparison.Ordinal);
        if (first <= 0)
        {
            return false;
        }

        var second = line.IndexOf(' ', first + 1);
        if (second <= first + 1 || second >= line.Length - 1 || line.IndexOf(' ', second + 1) >= 0)
        {
            return false;
        }

        firstPart = line[..first];
        secondPart = line[(first + 1)..second];
        thirdPart = line[(second + 1)..];
        return true;
    }

    private static bool IsSupportedVersion(string version) =>
        string.Equals(version, "HTTP/1.1", StringComparison.Ordinal)
        || string.Equals(version, "HTTP/1.0", StringComparison.Ordinal);

    internal static List<KeyValuePair<string, string>> ParseHeaders(string[] lines)
    {
        var headers = new List<KeyValuePair<string, string>>(Math.Max(0, lines.Length - 1));
        for (var i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                throw new InvalidDataException("Malformed HTTP header line");
            }

            var name = line[..colon];
            var rawValue = line[(colon + 1)..];
            if (!IsToken(name) || !IsValidHeaderValue(rawValue))
            {
                throw new InvalidDataException("Invalid HTTP header name or value");
            }

            headers.Add(new KeyValuePair<string, string>(name, rawValue.Trim(' ', '\t')));
        }

        return headers;
    }

    internal static bool ContainsControlOrLineBreak(string value)
    {
        foreach (var ch in value)
        {
            if (ch is < ' ' or '\x7F')
            {
                return true;
            }
        }

        return false;
    }

    internal static bool IsToken(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (!IsTokenChar(ch))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTokenChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || TokenSpecials.Contains(ch, StringComparison.Ordinal);

    private static bool IsVisibleAscii(string value)
    {
        if (value.Length == 0)
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (ch is <= ' ' or >= '\x7F')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidHeaderValue(string value)
    {
        foreach (var ch in value)
        {
            if (ch is (< ' ' and not '\t') or '\x7F')
            {
                return false;
            }
        }

        return true;
    }
}
