using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Where the agent CLIs keep their records.</summary>
internal static partial class LauncherServiceCollectionExtensions
{
    // The owner's Codex sessions, then the separate agent home's.
    private static string[] CodexSessionRoots(Func<string, string?> environment, SindriSettings settings) =>
        [
            Path.Combine(LauncherStartup.NonEmpty(environment("CODEX_HOME")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex"), "sessions"),
            $"{AgentHomes.For(settings.Home, AgentId.From("codex"))}/sessions",
        ];

    /// <summary>The Claude Code transcript folders: the owner's, then the separate agent home's.</summary>
    private static string[] ClaudeProjectRoots(Func<string, string?> environment, SindriSettings settings)
    {
        var owner = LauncherStartup.NonEmpty(environment("CLAUDE_CONFIG_DIR")) ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        return [Path.Combine(owner, "projects"), $"{AgentHomes.For(settings.Home, AgentId.From("claude-code"))}/projects"];
    }
}
