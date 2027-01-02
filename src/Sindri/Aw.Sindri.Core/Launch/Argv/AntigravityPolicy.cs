using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Execution;

namespace Aw.Sindri.Core.Launch.Argv;

/// <summary>One print turn with the workflow's scoped commands.</summary>
internal static class AntigravityPolicy
{
    internal static Result<IReadOnlyList<string>> Arguments(StepPolicy policy, string? workDir)
    {
        if (policy.Mode != StepPermissionMode.Default || workDir is null ||
            !Placeholders.IsAbsolute(workDir) || !string.Equals(policy.WritablePath, workDir, StringComparison.Ordinal))
        {
            return SindriErrors.LaunchFormUnsupported.With("agy-print requires a default-mode worktree Step");
        }

        var allow = new JsonArray();
        foreach (var tool in policy.AllowedTools)
        {
            if (Permission(tool) is not { } permission)
            {
                return SindriErrors.LaunchFormUnsupported.With("agy-print cannot express this tool permission");
            }

            allow.Add((JsonNode)permission);
            if (string.Equals(permission, "mcp(sindri/*)", StringComparison.Ordinal))
            {
                allow.Add((JsonNode)"mcp(sindri-launch/*)");   // the same tools under the name a launch gives them (AntigravityLaunchMcp)
            }
        }

        var settings = new JsonObject
        {
            ["permissions"] = new JsonObject { ["allow"] = allow },
            // why: skill Steps read $AW_SINDRI_RUN_DIR/request.json and write $AW_RESULT_FILE / $AW_DIR outside the worktree; Sindri's outer sandbox enforces the real boundary.
            ["allowNonWorkspaceAccess"] = policy.TurnMarkers,
            // why: macOS Seatbelt cannot nest sandbox-exec inside Sindri's outer Seatbelt (sandbox_apply: Operation not permitted); Sindri confines the process.
            ["enableTerminalSandbox"] = false,
            ["trustedWorkspaces"] = new JsonArray(workDir),
        };
        // why: agy --print wraps run_command in nested macOS sandbox-exec unless --dangerously-skip-permissions is set; Sindri's outer sandbox confines filesystem and network.
        return Results.Success<IReadOnlyList<string>>(policy.TurnMarkers
            ? ["--settings", settings.ToJsonString(), "--dangerously-skip-permissions"]
            : ["--settings", settings.ToJsonString(), "--dangerously-skip-permissions", "--disable-slash-commands"]);
    }

    private static string? Permission(string tool) => tool switch
    {
        "Bash(sindri workflow complete:*)" or "Bash(sindri workflow status:*)" or "Bash(sindri workflow events:*)"
            or "Bash(git add:*)" or "Bash(git commit:*)" or "Bash(git status:*)" or "Bash(git diff:*)"
            or "Bash(git push:*)" or "Bash(gh pr:*)" or "Bash(gh issue:*)" => $"command({tool[5..^3]})",
        "mcp__sindri" => "mcp(sindri/*)",
        _ => null,
    };
}
