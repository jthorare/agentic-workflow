namespace Aw.Judge.Infrastructure.Providers;

/// <summary>AW_JUDGE_JEV_URL (loopback stand-in for tests) and AW_JUDGE_JEV_REGION ('us' selects TypeSafe's US-only api.us.typesafe.ai endpoint).</summary>
internal static class JevEndpoint
{
    /// <summary>The environment variable for a loopback test stub.</summary>
    public const string Variable = "AW_JUDGE_JEV_URL";

    /// <summary>The environment variable for regional routing ('us' -> api.us.typesafe.ai).</summary>
    public const string RegionVariable = "AW_JUDGE_JEV_REGION";

    private static readonly Uri _usEndpoint = new("https://api.us.typesafe.ai/v1/systemone");

    /// <summary>Resolves the setting.</summary>
    /// <param name="value">The URL variable's value, or null when unset or empty.</param>
    /// <param name="warn">Told once when the value is set but not a loopback http(s) URL.</param>
    /// <param name="region">Optional region variable ('us' routes to api.us.typesafe.ai when no loopback URL is set).</param>
    /// <returns>The URL to use, or null for the default Jev endpoint.</returns>
    public static Uri? Resolve(string? value, Action<string> warn, string? region = null)
    {
        ArgumentNullException.ThrowIfNull(warn);
        if (!string.IsNullOrEmpty(value))
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal) || string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
                && (uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)))
            {
                return uri;
            }

            warn($"{Variable} is not a loopback URL; using the real Jev");
        }

        if (string.Equals(region?.Trim(), "us", StringComparison.OrdinalIgnoreCase))
        {
            return _usEndpoint;
        }

        return null;
    }
}
