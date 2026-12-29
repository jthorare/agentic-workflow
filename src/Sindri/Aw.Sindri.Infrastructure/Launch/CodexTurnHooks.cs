using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// The turn hooks of a Codex skill Step (skill flows S-0, Codex section): Codex has no settings file to hand over like Claude Code's, so the Stop, UserPromptSubmit, PreToolUse and PostToolUse hooks that touch the
/// launch's marker files (<see cref="TurnHookCommands"/>) go in the worktree's project file '.codex/hooks.json', which Codex runs when started with '--dangerously-bypass-hook-trust' (S-0 ran them that way). The user's
/// own '~/.codex' is untouched; the file is git-excluded so the Step's 'git add' never commits it. Codex has no StopFailure event, and a tool failure runs PostToolUse.
/// </summary>
internal static class CodexTurnHooks
{
    /// <summary>The file, relative to the worktree.</summary>
    internal const string RelativePath = ".codex/hooks.json";

    /// <summary>The flag that lets Codex run the project's hooks without persisted trust; the hooks are ours, so the file is vetted.</summary>
    internal const string TrustFlag = "--dangerously-bypass-hook-trust";

    /// <summary>The file's text.</summary>
    /// <returns>The JSON, one trailing newline.</returns>
    internal static byte[] Render()
    {
        static JsonObject Hook(string command, string? matcher = null)
        {
            var group = new JsonObject();
            if (matcher is not null)
            {
                group["matcher"] = matcher;
            }

            group["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = command });
            return group;
        }

        var document = new JsonObject
        {
            ["hooks"] = new JsonObject
            {
                ["Stop"] = new JsonArray(Hook(TurnHookCommands.Stop)),
                ["UserPromptSubmit"] = new JsonArray(Hook(TurnHookCommands.Prompt(markers: true, column: false))),
                ["PreToolUse"] = new JsonArray(Hook(TurnHookCommands.PreTool, ".*")),
                ["PostToolUse"] = new JsonArray(Hook(TurnHookCommands.PostTool, ".*")),
            },
        };
        return [.. Encoding.UTF8.GetBytes(document.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true })), .. "\n"u8];
    }

    /// <summary>Writes the file into the worktree and git-excludes it. A file already there with any other command is the repo's own and refuses the launch; ours is rewritten, also one an older Sindri wrote.</summary>
    /// <param name="workDir">The Step's worktree.</param>
    /// <param name="cancellationToken">Cancels the git query.</param>
    /// <returns>The file's path; an error when the repo has its own hooks file or the files can't be written.</returns>
    internal static async ValueTask<Result<string?>> Write(string workDir, CancellationToken cancellationToken)
    {
        var path = Path.Combine(workDir, RelativePath);
        try
        {
            if (File.Exists(path) && !IsOurs(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false)))
            {
                return SindriErrors.RequestInvalid.With($"{path} is the repo's own Codex hooks file, and a skill Step needs that path for its turn hooks (fix: move the repo's hooks to the user-level ~/.codex/hooks.json, or run this skill on Claude Code)");
            }

            if (await StepFactWriter.Excluded(workDir, [RelativePath], cancellationToken).ConfigureAwait(false) is { } excluded)
            {
                return excluded;
            }

            _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);   // why: RelativePath always has a directory part
            OwnerOnly.WriteAtomically(path, Render());
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return KernelErrors.Unavailable.With($"the Codex turn hooks could not be written to {path}: {e.Message}");
        }
    }

    // why: an upgrade changes the commands and the file stays in the worktree, so ours is told by its guard and not by its bytes (issue 5956)
    private static bool IsOurs(byte[] text)
    {
        try
        {
            return JsonNode.Parse(text) is JsonObject { Count: 1 } root
                && root["hooks"] is JsonObject { Count: > 0 } events
                && events.All(static e => e.Value is JsonArray { Count: > 0 } groups && groups.All(IsOurGroup));
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or ArgumentException)   // not JSON, or a key given twice
        {
            return false;
        }
    }

    private static bool IsOurGroup(JsonNode? group) =>
        group is JsonObject own && own["hooks"] is JsonArray { Count: > 0 } handlers
        && handlers.All(static h => h is JsonObject handler && handler["command"] is JsonValue value && value.TryGetValue<string>(out var command)
            && command.StartsWith(TurnHookCommands.Guard, StringComparison.Ordinal));

    /// <summary>
    /// Merges the turn-marker hooks ('Stop', 'UserPromptSubmit', 'PreToolUse', 'PostToolUse') into an existing
    /// user-level 'CODEX_HOME/hooks.json' (or creates it if absent). Codex runs hooks from 'CODEX_HOME/hooks.json' even when
    /// worktree-level '.codex/hooks.json' is skipped, so staging them here ensures '.turn-ended' is written on every turn.
    /// </summary>
    internal static bool MergeInto(string hooksPath)
    {
        try
        {
            var root = File.Exists(hooksPath) && JsonNode.Parse(File.ReadAllBytes(hooksPath)) is JsonObject existing ? existing : [];
            var hooks = root["hooks"] as JsonObject ?? (JsonObject)(root["hooks"] = new JsonObject());
            AppendHook(hooks, "Stop", BuildGroup(TurnHookCommands.Stop));
            AppendHook(hooks, "UserPromptSubmit", BuildGroup(TurnHookCommands.Prompt(markers: true, column: false)));
            AppendHook(hooks, "PreToolUse", BuildGroup(TurnHookCommands.PreTool, ".*"));
            AppendHook(hooks, "PostToolUse", BuildGroup(TurnHookCommands.PostTool, ".*"));
            OwnerOnly.WriteAtomically(hooksPath, [.. Encoding.UTF8.GetBytes(root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true })), .. "\n"u8]);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static JsonObject BuildGroup(string command, string? matcher = null)
    {
        var group = new JsonObject();
        if (matcher is not null)
        {
            group["matcher"] = matcher;
        }

        group["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = command });
        return group;
    }

    private static void AppendHook(JsonObject hooks, string eventName, JsonNode entry)
    {
        var target = hooks[eventName] as JsonArray ?? (JsonArray)(hooks[eventName] = new JsonArray());
        target.Add(entry);
    }
}
