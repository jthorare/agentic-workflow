using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Aw.Workshop.Infrastructure.Proxy;

internal static class ProxyAuth
{
    internal const string CookieName = "__sindri_workshop";
    internal const string TokenHeaderName = "X-Sindri-Workshop-Token";
    internal const string BootstrapPath = "/_sindri/bootstrap";

    internal static bool IsValidHost(HttpRequestHead head, IPEndPoint listener)
    {
        if (!head.TryGetSingleHeader("Host", out var host) || string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        var trimmed = host.Trim();
        return MatchesListener(trimmed, "", listener);
    }

    internal static bool IsValidOrigin(HttpRequestHead head, IPEndPoint listener)
    {
        var origins = head.HeaderValues("Origin").ToList();
        if (origins.Count == 0)
        {
            return true;
        }

        if (origins.Count > 1)
        {
            return false;
        }

        var trimmed = origins[0].Trim();
        return MatchesListener(trimmed, "http://", listener);
    }

    private static bool MatchesListener(string value, string prefix, IPEndPoint listener)
    {
        var local = string.Create(CultureInfo.InvariantCulture, $"{prefix}localhost:{listener.Port}");
        return IPAddress.IsLoopback(listener.Address)
            && (string.Equals(value, local, StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, prefix + listener, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool TryMatchBootstrap(HttpRequestHead head, out string? token)
    {
        token = null;
        if (!string.Equals(head.Method, "GET", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var queryIndex = head.Target.IndexOf('?', StringComparison.Ordinal);
        var path = queryIndex >= 0 ? head.Target[..queryIndex] : head.Target;
        if (!string.Equals(path, BootstrapPath, StringComparison.Ordinal))
        {
            return false;
        }

        token = queryIndex >= 0 ? ReadQueryParam(head.Target[(queryIndex + 1)..], "token") : null;
        return true;
    }

    internal static bool HasValidToken(HttpRequestHead head, string expectedToken)
    {
        if (ConstantTimeEquals(head.FirstHeader(TokenHeaderName)?.Trim(), expectedToken))
        {
            return true;
        }

        foreach (var cookieHeader in head.HeaderValues("Cookie"))
        {
            if (CookieMatchesToken(cookieHeader, expectedToken))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool ConstantTimeEquals(string? candidate, string expected)
    {
        if (string.IsNullOrEmpty(candidate))
        {
            return false;
        }

        var actualBytes = Encoding.UTF8.GetBytes(candidate);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    internal static string? StripProxyCookie(string cookieHeader)
    {
        var kept = new List<string>();
        foreach (var part in cookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            var name = eq > 0 ? part[..eq].Trim() : part;
            if (!string.Equals(name, CookieName, StringComparison.Ordinal))
            {
                kept.Add(part);
            }
        }

        return kept.Count == 0 ? null : string.Join("; ", kept);
    }

    internal static string BuildBootstrapCookieHeader(string token) =>
        $"{CookieName}={token}; HttpOnly; SameSite=Strict; Path=/";

    private static bool CookieMatchesToken(string cookieHeader, string expectedToken)
    {
        foreach (var part in cookieHeader.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0
                && string.Equals(part[..eq].Trim(), CookieName, StringComparison.Ordinal)
                && ConstantTimeEquals(part[(eq + 1)..].Trim(), expectedToken))
            {
                return true;
            }
        }

        return false;
    }

    private static string? ReadQueryParam(string query, string key)
    {
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0 && string.Equals(pair[..eq], key, StringComparison.Ordinal))
            {
                return Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        }

        return null;
    }
}
