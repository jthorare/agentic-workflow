using System.Globalization;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Policy promoting specific host[:port] authorities from <see cref="UrlTrustTier.Foreign"/> to Owned or Preview.</summary>
/// <param name="OwnedOrigins">Explicitly owned host or host:port entries (for example localhost:5173).</param>
/// <param name="PreviewOrigins">Explicitly trusted shared preview host or host:port entries.</param>
public sealed record TrustPolicy(IReadOnlyList<string> OwnedOrigins, IReadOnlyList<string> PreviewOrigins)
{
    /// <summary>Empty policy that classifies every URL as <see cref="UrlTrustTier.Foreign"/>.</summary>
    public static TrustPolicy Empty { get; } = new([], []);

    /// <summary>Classifies a URI into a D5 trust tier, defaulting to <see cref="UrlTrustTier.Foreign"/>.</summary>
    /// <param name="uri">URI to classify.</param>
    /// <returns>The resolved trust tier.</returns>
    public UrlTrustTier Classify(Uri? uri)
    {
        if (uri is null || !uri.IsAbsoluteUri || !IsHttpScheme(uri.Scheme) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return UrlTrustTier.Foreign;
        }

        var host = uri.Host.ToLowerInvariant();
        var hostPort = string.Create(CultureInfo.InvariantCulture, $"{host}:{uri.Port}");
        if (MatchesAny(OwnedOrigins, host, hostPort))
        {
            return UrlTrustTier.Owned;
        }

        return MatchesAny(PreviewOrigins, host, hostPort) ? UrlTrustTier.Preview : UrlTrustTier.Foreign;
    }

    /// <summary>Parses and classifies a raw URL string, defaulting to <see cref="UrlTrustTier.Foreign"/> on invalid input.</summary>
    /// <param name="rawUrl">Raw URL string.</param>
    /// <returns>The resolved trust tier.</returns>
    public UrlTrustTier Classify(string? rawUrl) =>
        Uri.TryCreate(rawUrl?.Trim(), UriKind.Absolute, out var uri) ? Classify(uri) : UrlTrustTier.Foreign;

    private static bool IsHttpScheme(string scheme) =>
        string.Equals(scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
        || string.Equals(scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase);

    private static bool MatchesAny(IReadOnlyList<string> entries, string host, string hostPort)
    {
        foreach (var entry in entries)
        {
            var normalized = entry.Trim().ToLowerInvariant();
            if (normalized.Length == 0)
            {
                continue;
            }

            if (string.Equals(normalized, hostPort, StringComparison.Ordinal)
                || string.Equals(normalized, host, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
