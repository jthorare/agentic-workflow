using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Target world endpoint and trust classification for the non-web Workshop HTTP surface.</summary>
/// <param name="BaseUrl">Absolute http:// or https:// base URL.</param>
/// <param name="Tier">Resolved trust tier (Owned, Preview, or Foreign).</param>
/// <param name="FrontDoorPort">Expected loopback front-door port when Owned.</param>
/// <param name="AuthToken">Optional per-world front-door token.</param>
public sealed record HttpSurfaceTarget(
    string BaseUrl,
    HttpTrustTier Tier,
    int FrontDoorPort = 0,
    string? AuthToken = null)
{
    /// <summary>Validates <paramref name="url"/> and classifies its trust tier (Owned requires matching loopback port and non-empty auth token).</summary>
    /// <param name="url">Candidate base URL.</param>
    /// <param name="frontDoorPort">Loopback front-door port owned by Sindri, or 0 when none.</param>
    /// <param name="authToken">Per-world front-door token, or null when unowned.</param>
    /// <param name="previewHosts">Optional allowlist of preview hostnames.</param>
    /// <returns>The validated target or SND-WORKSHOP-010.</returns>
    public static Result<HttpSurfaceTarget> Create(string url, int frontDoorPort = 0, string? authToken = null, IReadOnlyList<string>? previewHosts = null)
    {
        if (!TryNormalizeUrl(url, out var uri))
        {
            return SindriErrors.WorkshopHttpInvalid.With("Enter a full http:// or https:// URL");
        }

        var tier = Classify(uri, frontDoorPort, authToken, previewHosts);
        var normalized = uri.GetLeftPart(UriPartial.Authority);
        return new HttpSurfaceTarget(normalized, tier, frontDoorPort, authToken);
    }

    private static bool TryNormalizeUrl(string? url, out Uri uri)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed)
            || (parsed.Scheme is not ("http" or "https")))
        {
            uri = null!;   // why: false return guarantees callers never read uri
            return false;
        }

        uri = parsed;
        return true;
    }

    private static HttpTrustTier Classify(Uri uri, int frontDoorPort, string? authToken, IReadOnlyList<string>? previewHosts)
    {
        if (frontDoorPort > 0 && !string.IsNullOrWhiteSpace(authToken) && IsLoopbackHost(uri.Host) && uri.Port == frontDoorPort)
        {
            return HttpTrustTier.Owned;
        }

        if (previewHosts is not null && previewHosts.Any(h => string.Equals(h, uri.Host, StringComparison.OrdinalIgnoreCase)))
        {
            return HttpTrustTier.Preview;
        }

        return HttpTrustTier.Foreign;
    }

    private static bool IsLoopbackHost(string host) =>
        string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "::1", StringComparison.Ordinal)
        || string.Equals(host, "[::1]", StringComparison.Ordinal);
}
