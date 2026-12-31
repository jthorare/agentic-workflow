using System.Globalization;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Pure formatter for the macOS WKWebView applicationNameForUserAgent Safari token (issue 7463).
/// Produces "Version/&lt;major&gt;.&lt;minor&gt; Safari/605.1.15" and falls back to <see cref="Default"/> on any
/// missing, malformed, or outdated Safari version string.
/// </summary>
internal static class MacWebViewUserAgent
{
    internal const int MinimumSupportedMajor = 17;
    internal const int DefaultMajor = 18;
    internal const int DefaultMinor = 3;
    internal const string WebKitVersion = "605.1.15";
    internal const string Default = "Version/18.3 Safari/605.1.15";

    /// <summary>
    /// Formats a Safari applicationNameForUserAgent token from a major.minor or
    /// major.minor.patch version string, falling back to <see cref="Default"/> when invalid or below
    /// <see cref="MinimumSupportedMajor"/>.
    /// </summary>
    /// <param name="safariShortVersion">A Safari short version string such as "18.3" or "18.3.1".</param>
    /// <returns>A valid "Version/&lt;major&gt;.&lt;minor&gt; Safari/605.1.15" token.</returns>
    internal static string Format(string? safariShortVersion) =>
        TryParseVersion(safariShortVersion, out var major, out var minor)
            ? FormatToken(major, minor)
            : Default;

    /// <summary>
    /// Formats a Safari applicationNameForUserAgent token from numeric major and minor components,
    /// falling back to <see cref="Default"/> when <paramref name="major"/> is below
    /// <see cref="MinimumSupportedMajor"/> or <paramref name="minor"/> is negative.
    /// </summary>
    /// <param name="major">The Safari major version.</param>
    /// <param name="minor">The Safari minor version.</param>
    /// <returns>A valid "Version/&lt;major&gt;.&lt;minor&gt; Safari/605.1.15" token.</returns>
    internal static string Format(int major, int minor) =>
        major >= MinimumSupportedMajor && minor >= 0
            ? FormatToken(major, minor)
            : Default;

    private static string FormatToken(int major, int minor) =>
        string.Create(CultureInfo.InvariantCulture, $"Version/{major}.{minor} Safari/{WebKitVersion}");

    private static bool TryParseVersion(string? raw, out int major, out int minor)
    {
        major = 0;
        minor = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var trimmed = raw.AsSpan().Trim();
        var firstDot = trimmed.IndexOf('.');
        if (firstDot <= 0 || firstDot == trimmed.Length - 1)
        {
            return false;
        }

        var majorPart = trimmed[..firstDot];
        var remainder = trimmed[(firstDot + 1)..];
        var secondDot = remainder.IndexOf('.');
        ReadOnlySpan<char> minorPart;
        if (secondDot < 0)
        {
            minorPart = remainder;
        }
        else
        {
            minorPart = remainder[..secondDot];
            var patchPart = remainder[(secondDot + 1)..];
            if (!TryParseSegment(patchPart, out _))
            {
                return false;
            }
        }

        return TryParseSegment(majorPart, out major)
            && TryParseSegment(minorPart, out minor)
            && major >= MinimumSupportedMajor;
    }

    private static bool TryParseSegment(ReadOnlySpan<char> segment, out int value)
    {
        if (segment.IsEmpty || !IsAsciiDigitsOnly(segment))
        {
            value = 0;
            return false;
        }

        return int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool IsAsciiDigitsOnly(ReadOnlySpan<char> segment)
    {
        foreach (var ch in segment)
        {
            if (ch is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }
}
