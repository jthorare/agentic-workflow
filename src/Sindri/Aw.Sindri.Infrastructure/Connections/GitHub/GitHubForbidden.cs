using System.Net;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Connections.GitHub;

/// <summary>
/// The two GitHub 403s that are not a refused credential (#5150): the organization wants the token authorized for SAML SSO (an X-GitHub-SSO header), and a
/// secondary rate limit that GitHub names only in the error message, with no rate-limit header. A new sign-in or key fixes neither. Only api.github.com is read
/// this way, so another provider's 403 is untouched. No error made here holds the header's link, the body or the credential.
/// </summary>
internal static class GitHubForbidden
{
    private const string Host = "api.github.com";
    private const string SsoHeader = "X-GitHub-SSO";
    private const string SecondaryRateLimitWords = "secondary rate";
    private const int MaxBodyBytes = 8 * 1024;

    /// <summary>GitHub's wait for a secondary rate limit that names no time: "at least one minute".</summary>
    internal static TimeSpan SecondaryWait { get; } = TimeSpan.FromSeconds(60);

    /// <summary>Whether the request went to GitHub's API host.</summary>
    internal static bool IsGitHub(Uri? uri) => uri is not null && IsGitHubHost(uri.Host);

    /// <summary>Whether a host name is GitHub's API host.</summary>
    internal static bool IsGitHubHost(string host) => string.Equals(host, Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a GitHub answer is the SSO refusal: a 403 with the X-GitHub-SSO header.</summary>
    internal static bool IsSso(HttpResponseMessage response) => response.StatusCode == HttpStatusCode.Forbidden && response.Headers.Contains(SsoHeader);

    /// <summary>SND-CONN-021 in plain words.</summary>
    internal static Error SsoRequired() =>
        SindriErrors.ConnectionSsoRequired.With("GitHub refused the request: the organization needs this token authorized for SSO (fix: authorize the token for the organization in GitHub's token settings; signing in again does not fix it)");

    /// <summary>Whether a GitHub 403's body names a secondary rate limit. Reads at most <see cref="MaxBodyBytes"/>; a longer body is not one.</summary>
    internal static async ValueTask<bool> NamesSecondaryRateLimit(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.Forbidden)
        {
            return false;
        }

        var buffer = new byte[MaxBodyBytes + 1];
        var read = 0;
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            int got;
            while (read < buffer.Length && (got = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false)) > 0)
            {
                read += got;
            }
        }

        return read is > 0 and <= MaxBodyBytes && NamesSecondaryRateLimit(buffer.AsMemory(0, read));
    }

    /// <summary>Whether a GitHub 403's body, already read, names a secondary rate limit.</summary>
    internal static bool NamesSecondaryRateLimit(string body) =>
        body.Length is > 0 and <= MaxBodyBytes && NamesSecondaryRateLimit(System.Text.Encoding.UTF8.GetBytes(body));

    private static bool NamesSecondaryRateLimit(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String
                && message.GetString() is { } text && text.Contains(SecondaryRateLimitWords, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)   // GetString throws the second on text that is not valid Unicode
        {
            return false;
        }
    }
}
