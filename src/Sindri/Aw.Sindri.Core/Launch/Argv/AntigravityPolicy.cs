using System.Text.Json.Nodes;
using Aw.Kernel;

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
        }

        var settings = new JsonObject
        {
            ["permissions"] = new JsonObject { ["allow"] = allow },
            ["allowNonWorkspaceAccess"] = false,
            ["trustedWorkspaces"] = new JsonArray(workDir),
        };
        return Results.Success<IReadOnlyList<string>>(policy.TurnMarkers
            ? ["--settings", settings.ToJsonString()]
            : ["--settings", settings.ToJsonString(), "--disable-slash-commands"]);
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
