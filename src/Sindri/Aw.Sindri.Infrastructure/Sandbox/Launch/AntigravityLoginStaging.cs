using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Infrastructure.Sandbox.Launch;

/// <summary>Stages an Antigravity login directory for a sandboxed launch: MCP config, CLI settings, completed onboarding marker, turn hooks, and skills.</summary>
internal static class AntigravityLoginStaging
{
    private static ReadOnlySpan<byte> DefaultOnboardingJson =>
        "{\"consumerOnboardingComplete\":true,\"enterpriseOnboardingComplete\":true,\"onboardingComplete\":true}\n"u8;

    internal static bool Stage(PreparedLogin login, McpTarget target, LaunchRequest request, string ownerHome)
    {
        try
        {
            var config = login.Handle.Value + "/config";
            OwnerOnly.EnsureDirectory(config);
            OwnerOnly.WriteAtomically(config + "/mcp_config.json", McpLaunchConfig.Render(target, request.Launch));
            var cliDir = login.Handle.Value + "/antigravity-cli";
            OwnerOnly.EnsureDirectory(cliDir);
            var cliSettings = cliDir + "/settings.json";
            if (!File.Exists(cliSettings))
            {
                OwnerOnly.WriteAtomically(cliSettings, "{}\n"u8.ToArray());
            }

            StageOnboarding(cliDir, ownerHome);

            if (request.Step?.Policy?.TurnMarkers == true || request.Skill is not null)
            {
                OwnerOnly.WriteAtomically(config + "/hooks.json", AntigravityTurnHooks.Render());
            }

            return request.Skill is not { } skill || AntigravitySkillStaging.Stage(config, skill, ownerHome);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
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
