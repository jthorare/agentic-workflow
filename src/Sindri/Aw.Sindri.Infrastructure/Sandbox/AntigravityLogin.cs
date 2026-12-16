using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Sandbox;

/// <summary>Give agy a fresh .gemini directory and only the short-lived login. Never bind the owner's home, hooks or settings.</summary>
internal static class AntigravityLogin
{
    private const string TokenFile = "/antigravity-cli/antigravity-oauth-token";

    internal static LoginStatus Probe(string home, TimeProvider clock)
    {
        try
        {
            var login = Read(home);
            var token = login["token"];
            if (token?["expiry"] is JsonValue value && value.TryGetValue<DateTimeOffset>(out var expiry)
                && token["access_token"] is JsonValue access && access.TryGetValue<string>(out var text) && !string.IsNullOrEmpty(text))
            {
                return expiry > clock.GetUtcNow()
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
        if (login["token"] is not JsonObject token)
        {
            throw new IOException("missing Antigravity login");
        }

        _ = token.Remove("refresh_token");
        OwnerOnly.EnsureDirectory(directory + "/antigravity-cli");
        OwnerOnly.WriteAtomically(directory + TokenFile, System.Text.Encoding.UTF8.GetBytes(login.ToJsonString()));
        var config = home + "/.gemini";
        return new PreparedLogin(ModelLoginSource.OwnerCopy, [new LoginMount(directory, config, MountMode.ReadWrite)],
            new Dictionary<string, string>(StringComparer.Ordinal), [config], new LoginHandle(directory));
    }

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
