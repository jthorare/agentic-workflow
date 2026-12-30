using System.Security.Cryptography;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal static class TraceparentCodec
{
    private const int ExpectedLength = 55;

    internal static string ResolveOrCreate(string? incoming)
    {
        if (incoming is not null)
        {
            var trimmed = incoming.Trim();
            if (IsValid(trimmed))
            {
                return trimmed.ToLowerInvariant();
            }
        }

        var traceId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        var spanId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8));
        return $"00-{traceId}-{spanId}-01";
    }

    internal static bool IsValid(string value)
    {
        if (value.Length != ExpectedLength || value[2] != '-' || value[35] != '-' || value[52] != '-')
        {
            return false;
        }

        var version = value.AsSpan(0, 2);
        var traceId = value.AsSpan(3, 32);
        var spanId = value.AsSpan(36, 16);
        var flags = value.AsSpan(53, 2);
        return IsHex(version) && !version.Equals("ff", StringComparison.OrdinalIgnoreCase)
            && IsNonZeroHex(traceId) && IsNonZeroHex(spanId) && IsHex(flags);
    }

    private static bool IsNonZeroHex(ReadOnlySpan<char> span) =>
        IsHex(span) && span.ContainsAnyExcept('0');

    private static bool IsHex(ReadOnlySpan<char> span)
    {
        foreach (var ch in span)
        {
            if (!char.IsAsciiHexDigit(ch))
            {
                return false;
            }
        }

        return true;
    }
}
