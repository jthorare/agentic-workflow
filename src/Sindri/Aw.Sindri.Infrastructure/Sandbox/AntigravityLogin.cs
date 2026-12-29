using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>Give agy a fresh .gemini directory with an isolated copy of the owner's OAuth login. Never bind the owner's home, hooks or settings.</summary>
internal static class AntigravityLogin
{
    internal const string TokenFile = "/antigravity-cli/antigravity-oauth-token";
    internal const string McpConfigFile = "/config/mcp_config.json";
    private const int MaxMcpConfigBytes = 1_048_576;

    internal static LoginStatus Probe(string home, TimeProvider clock)
    {
        try
        {
            var login = Read(home);
            if (login["token"] is JsonObject token
                && token["expiry"] is JsonValue value && value.TryGetValue<DateTimeOffset>(out var expiry)
                && token["access_token"] is JsonValue access && access.TryGetValue<string>(out var text) && !string.IsNullOrEmpty(text))
            {
                // why: Google OAuth2 access tokens last ~1h and refresh tokens do not rotate, so agy refreshes seamlessly in-process when refresh_token is present
                return expiry > clock.GetUtcNow() || HasRefreshToken(token)
                    ? new LoginStatus(LoginState.Ready, ModelLoginSource.OwnerCopy, ExpiresAt: expiry)
                    : new LoginStatus(LoginState.Expired, ModelLoginSource.OwnerCopy, "refresh the login with agy login");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Treat missing or unreadable login files as unavailable.
        }

        return new LoginStatus(LoginState.Missing, ModelLoginSource.OwnerCopy, "sign in with agy login");
    }

    internal static PreparedLogin Copy(string home, string directory)
    {
        var login = Read(home);
        if (login["token"] is not JsonObject)
        {
            throw new IOException("missing Antigravity login");
        }

        // why: keep refresh_token in the 0600 per-launch copy (DeniedReads-protected, removed on Release) so multi-turn
        // interactive runs past the 1h access-token window refresh via oauth2.googleapis.com instead of failing mid-turn;
        // Google consumer OAuth2 refresh tokens are reusable and do not invalidate the owner's host login.
        OwnerOnly.EnsureDirectory(directory + "/antigravity-cli");
        OwnerOnly.WriteAtomically(directory + TokenFile, System.Text.Encoding.UTF8.GetBytes(login.ToJsonString()));
        CopyMcpConfig(home, directory);
        var config = home + "/.gemini";
        return new PreparedLogin(ModelLoginSource.OwnerCopy, [new LoginMount(directory, config, MountMode.ReadWrite)],
            new Dictionary<string, string>(StringComparer.Ordinal), [config], new LoginHandle(directory));
    }

    private static void CopyMcpConfig(string home, string directory)
    {
        var source = home + "/.gemini" + McpConfigFile;
        if (!File.Exists(source))
        {
            return;
        }

        try
        {
            var raw = File.ReadAllBytes(source);
            if (raw.Length is 0 or > MaxMcpConfigBytes || JsonNode.Parse(raw) is not JsonObject)
            {
                return;
            }

            OwnerOnly.EnsureDirectory(directory + "/config");
            OwnerOnly.WriteAtomically(directory + McpConfigFile, raw);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Skip unreadable or malformed MCP configs rather than refusing login preparation.
        }
    }

    private static bool HasRefreshToken(JsonObject token) =>
        token["refresh_token"] is JsonValue refresh && refresh.TryGetValue<string>(out var value) && !string.IsNullOrWhiteSpace(value);

    private static JsonObject Read(string home)
    {
        try
        {
            var path = home + "/.gemini" + TokenFile;
            if (new FileInfo(path) is not { LinkTarget: null, Length: > 0 and <= 65536 })
            {
                throw new IOException("invalid Antigravity login file");
            }

            return JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject ?? throw new IOException("invalid Antigravity login");
        }
        catch (JsonException ex)
        {
            throw new IOException("invalid Antigravity login", ex);
        }
    }
}
