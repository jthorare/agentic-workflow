using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mcp;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Infrastructure.Confinement;

/// <summary>Stages an Antigravity login directory for a sandboxed launch: MCP config, CLI settings, completed onboarding marker, turn hooks, and skills.</summary>
internal static class AntigravityLoginStaging
{
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    private static ReadOnlySpan<byte> DefaultOnboardingJson =>
        "{\"consumerOnboardingComplete\":true,\"enterpriseOnboardingComplete\":true,\"onboardingComplete\":true}\n"u8;

    internal static bool Stage(PreparedLogin login, McpTarget target, LaunchRequest request, string ownerHome)
    {
        try
        {
            var config = login.Handle.Value + "/config";
            OwnerOnly.EnsureDirectory(config);
            StageMcpConfig(config + "/mcp_config.json", target, request.Launch);
            var cliDir = login.Handle.Value + "/antigravity-cli";
            OwnerOnly.EnsureDirectory(cliDir);
            var cliSettings = cliDir + "/settings.json";
            if (!File.Exists(cliSettings))
            {
                OwnerOnly.WriteAtomically(cliSettings, CliSettings(request));
            }

            StageOnboarding(cliDir, ownerHome);

            if (request.Step?.Policy?.TurnMarkers == true || request.Skill is not null)
            {
                OwnerOnly.WriteAtomically(config + "/hooks.json", AntigravityTurnHooks.Render());
            }
            else if (request.Attended)
            {
                var hooks = request.Mode == LaunchMode.Resume || request.Opening is not null
                    ? AntigravityTurnHooks.Render(request.Mode == LaunchMode.Resume)
                    : AntigravityTurnHooks.RenderStart();
                OwnerOnly.WriteAtomically(config + "/hooks.json", hooks);
            }

            return request.Skill is not { } skill || AntigravitySkillStaging.Stage(config, skill, ownerHome);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static byte[] CliSettings(LaunchRequest request)
    {
        if (!request.Attended)
        {
            return "{}\n"u8.ToArray();
        }

        var workDir = (request.Worktree ?? request.RepoPath).TrimEnd('/');
        if (workDir.Length == 0)
        {
            return "{}\n"u8.ToArray();
        }

        var settings = new JsonObject { ["trustedWorkspaces"] = new JsonArray(workDir) };
        return Encoding.UTF8.GetBytes(settings.ToJsonString(_indented) + "\n");
    }

    // Preserve any registered host MCP servers copied by AntigravityLogin.Copy while writing this launch's scoped 'sindri' entry.
    private static void StageMcpConfig(string path, McpTarget target, LaunchId launch)
    {
        var rendered = McpLaunchConfig.Render(target, launch);
        if (!File.Exists(path))
        {
            OwnerOnly.WriteAtomically(path, rendered);
            return;
        }

        try
        {
            if (JsonNode.Parse(File.ReadAllBytes(path)) is JsonObject existing
                && JsonNode.Parse(rendered) is JsonObject sindriDoc
                && sindriDoc["mcpServers"] is JsonObject sindriServers
                && sindriServers[McpScope.ServerName]?.DeepClone() is { } sindriServer)
            {
                if (existing["mcpServers"] is not JsonObject servers)
                {
                    servers = [];
                    existing["mcpServers"] = servers;
                }

                servers[McpScope.ServerName] = sindriServer;
                OwnerOnly.WriteAtomically(path, Encoding.UTF8.GetBytes(existing.ToJsonString(_indented) + "\n"));
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Fall back to the Sindri-only config when the copied host config cannot be parsed or merged.
        }

        OwnerOnly.WriteAtomically(path, rendered);
    }

    // agy checks <home>/.gemini/antigravity-cli/cache/onboarding.json to decide whether to show its interactive
    // color-scheme and Terms of Service wizard on startup. Copy the owner's marker when present or seed a
    // completed marker so interactive workflow runs start straight into the skill prompt.
    private static void StageOnboarding(string cliDir, string ownerHome)
    {
        var cacheDir = cliDir + "/cache";
        OwnerOnly.EnsureDirectory(cacheDir);
        var destination = cacheDir + "/onboarding.json";
        if (File.Exists(destination))
        {
            return;
        }

        var source = Path.Combine(ownerHome, ".gemini", "antigravity-cli", "cache", "onboarding.json");
        var bytes = File.Exists(source) ? File.ReadAllBytes(source) : DefaultOnboardingJson.ToArray();
        OwnerOnly.WriteAtomically(destination, bytes);
    }
}
