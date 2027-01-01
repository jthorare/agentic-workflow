using System.Globalization;
using System.Xml;

namespace Aw.Sindri.Ui.Desktop;

/// <summary>
/// Resolves and formats the macOS WKWebView applicationNameForUserAgent Safari token (issue 7463).
/// Produces "Version/&lt;major&gt;.&lt;minor&gt; Safari/605.1.15" from Safari's Info.plist on macOS,
/// falling back to <see cref="Default"/> on any missing, malformed, unreadable, or outdated version.
/// </summary>
internal static class MacWebViewUserAgent
{
    internal const int MinimumSupportedMajor = 17;
    internal const int DefaultMajor = 18;
    internal const int DefaultMinor = 3;
    internal const string WebKitVersion = "605.1.15";
    internal const string Default = "Version/18.3 Safari/605.1.15";
    internal const string SafariInfoPlistPath = "/Applications/Safari.app/Contents/Info.plist";

    private const string ShortVersionKey = "CFBundleShortVersionString";

    private static readonly Lazy<string> _cachedCurrent = new(static () => Resolve(ReadSystemSafariPlist));

    /// <summary>
    /// Cached Safari user-agent token resolved once from the host macOS Safari bundle,
    /// falling back to <see cref="Default"/> on non-macOS hosts or when the plist cannot be parsed.
    /// </summary>
    internal static string Current => _cachedCurrent.Value;

    /// <summary>
    /// Formats a Safari applicationNameForUserAgent token from a major.minor or
    /// major.minor.patch version string, falling back to <see cref="Default"/> when invalid or below
    /// <see cref="MinimumSupportedMajor"/>.
    /// </summary>
    /// <param name="safariShortVersion">A Safari short version string such as "18.3" or "27.3.1".</param>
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

    /// <summary>
    /// Extracts the top-level CFBundleShortVersionString value from an Apple XML property list.
    /// Returns <see langword="null"/> when the input is missing, binary, malformed, or lacks a top-level string value.
    /// </summary>
    /// <param name="plistXml">Raw UTF-8 XML text of an Info.plist.</param>
    /// <returns>The short version string when present at the top-level dictionary; otherwise <see langword="null"/>.</returns>
    internal static string? ReadShortVersionFromPlist(string? plistXml)
    {
        if (string.IsNullOrWhiteSpace(plistXml))
        {
            return null;
        }

        try
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
                IgnoreProcessingInstructions = true,
            };

            using var textReader = new StringReader(plistXml);
            using var reader = XmlReader.Create(textReader, settings);
            return ReadTopLevelShortVersion(reader);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// Formats a Safari user-agent token from raw Apple XML property-list text,
    /// falling back to <see cref="Default"/> when the version cannot be read or validated.
    /// </summary>
    /// <param name="plistXml">Raw UTF-8 XML text of an Info.plist.</param>
    /// <returns>A valid "Version/&lt;major&gt;.&lt;minor&gt; Safari/605.1.15" token.</returns>
    internal static string FromPlist(string? plistXml) =>
        Format(ReadShortVersionFromPlist(plistXml));

    /// <summary>
    /// Resolves a Safari user-agent token by calling <paramref name="readPlist"/> defensively,
    /// falling back to <see cref="Default"/> if reading throws or returns unusable plist content.
    /// </summary>
    /// <param name="readPlist">Delegate that reads the Safari Info.plist XML text or returns <see langword="null"/>.</param>
    /// <returns>A valid "Version/&lt;major&gt;.&lt;minor&gt; Safari/605.1.15" token.</returns>
    internal static string Resolve(Func<string?> readPlist)
    {
        ArgumentNullException.ThrowIfNull(readPlist);

        try
        {
            return FromPlist(readPlist());
        }
        catch (Exception)
        {
            return Default;
        }
    }

    private static string? ReadSystemSafariPlist() =>
        OperatingSystem.IsMacOS() && File.Exists(SafariInfoPlistPath)
            ? File.ReadAllText(SafariInfoPlistPath)
            : null;

    private static string? ReadTopLevelShortVersion(XmlReader reader)
    {
        if (!EnterElement(reader, "plist") || !EnterElement(reader, "dict"))
        {
            return null;
        }

        while (reader.MoveToContent() == XmlNodeType.Element)
        {
            if (!string.Equals(reader.Name, "key", StringComparison.Ordinal))
            {
                reader.Skip();
                continue;
            }

            var key = reader.ReadElementContentAsString();
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return null;
            }

            if (string.Equals(key, ShortVersionKey, StringComparison.Ordinal))
            {
                return ReadStringElement(reader);
            }

            reader.Skip();
        }

        return null;
    }

    private static bool EnterElement(XmlReader reader, string expectedName) =>
        reader.MoveToContent() == XmlNodeType.Element
        && string.Equals(reader.Name, expectedName, StringComparison.Ordinal)
        && !reader.IsEmptyElement
        && reader.Read();

    private static string? ReadStringElement(XmlReader reader)
    {
        if (!string.Equals(reader.Name, "string", StringComparison.Ordinal))
        {
            return null;
        }

        var value = reader.ReadElementContentAsString();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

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
