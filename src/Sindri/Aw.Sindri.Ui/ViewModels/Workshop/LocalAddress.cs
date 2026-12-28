using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>Which addresses the Workshop opens: web pages of this computer, and nothing else.</summary>
internal static class LocalAddress
{
    // Uri writes both in lower case.
    private static readonly string[] _schemes = ["http", "https"];
    private static readonly string[] _hosts = ["localhost", "127.0.0.1", "[::1]"];

    /// <summary>Reads what a person typed: a port alone is one of localhost, and without a scheme it is http.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The address, local or not; null when it is none.</returns>
    internal static Uri? Read(string text)
    {
        var typed = text.Trim();
        if (typed.Length == 0 || typed.Any(char.IsWhiteSpace))
        {
            return null;
        }

        if (typed.All(char.IsAsciiDigit))
        {
            // "http://5173" would read as the address 0.0.20.53
            return ushort.TryParse(typed, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port > 0
                ? new UriBuilder(Uri.UriSchemeHttp, "localhost", port).Uri
                : null;
        }

        var whole = typed.Contains("://", StringComparison.Ordinal) ? typed : "http://" + typed;
        return Uri.TryCreate(whole, UriKind.Absolute, out var address) ? address : null;
    }

    /// <summary>True for an http or https address of this computer: localhost, 127.0.0.1 or [::1].</summary>
    /// <param name="address">The address.</param>
    /// <returns>Whether it is local.</returns>
    internal static bool IsLocal(Uri address) =>
        _schemes.Contains(address.Scheme, StringComparer.Ordinal) && _hosts.Contains(address.Host, StringComparer.Ordinal);

    /// <summary>The address as a person would type it: no http:// and no lone slash at the end.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The words.</returns>
    internal static string Words(Uri address)
    {
        var words = address.Scheme == Uri.UriSchemeHttp ? address.AbsoluteUri["http://".Length..] : address.AbsoluteUri;
        return address.PathAndQuery == "/" && address.Fragment.Length == 0 ? words.TrimEnd('/') : words;
    }
}
