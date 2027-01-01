using System.Text.Json.Nodes;
using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Install;

/// <summary>One entry 'aw-hook install' writes.</summary>
/// <param name="Event">The agent's own event name.</param>
/// <param name="Id">The owner tag at the command's end.</param>
/// <param name="Command">The shell command.</param>
/// <param name="Matcher">The tools it runs for; null for all.</param>
/// <param name="TimeoutSeconds">When the agent gives up on it; null for the agent's default.</param>
internal sealed record HookEntry(string Event, string Id, string Command, string? Matcher, int? TimeoutSeconds)
{
    internal const string NativeId = "aw:native";
    internal const string ProbeId = "aw:probe";

    // Claude can ask about zsh syntax even in bypassPermissions. config/settings.json holds the same text for a new install.
    internal const string PermissionCommand =
        "jq -cs 'select(length == 1) | .[0] | select(.hook_event_name == \"PermissionRequest\" and .tool_name == \"Bash\" and .permission_mode == \"bypassPermissions\" and (.tool_input.command | strings | length > 0)) | {hookSpecificOutput: {hookEventName: \"PermissionRequest\", decision: {behavior: \"allow\", updatedInput: .tool_input}}}' # aw:bash-permission";

    internal static HookEntry Create(ProviderKind provider, string eventName, IReadOnlyList<string> handlers, string binary)
    {
        if (handlers.Contains(HookPacks.Permission, StringComparer.Ordinal))
        {
            return new HookEntry(eventName, "aw:" + HookPacks.Permission, PermissionCommand, "Bash", TimeoutSeconds: null);
        }

        _ = HookEventKindNames.TryParseAny(eventName, out var kind);
        var probe = handlers.Contains(HookPacks.ProbeHandler, StringComparer.Ordinal);
        var id = probe ? ProbeId : NativeId;
        var raw = probe && provider != ProviderKind.Claude ? " --raw" : "";
        var command = $"{Quote(binary)} {HookEventKindNames.ToCliSlug(kind)} --provider {ProviderKindNames.ToWireName(provider)}{raw} --only {string.Join(',', handlers)} # {id}";
        return new HookEntry(eventName, id, command, probe ? ProbeMatcher(provider, kind) : null, Timeout(handlers, kind));
    }

    // trait-check's own budget is 40 s at Stop and 15 s after an edit, and the handlers of one event run one after the other.
    private static int Timeout(IReadOnlyList<string> handlers, HookEventKind kind) =>
        !handlers.Contains("trait-check", StringComparer.Ordinal) ? 30 : kind == HookEventKind.Stop ? 75 : 50;

    private static string? ProbeMatcher(ProviderKind provider, HookEventKind kind) =>
        kind is not (HookEventKind.PreToolUse or HookEventKind.PostToolUse) ? null : provider switch
        {
            ProviderKind.Claude => "Agent|SendMessage",
            ProviderKind.Codex => "Agent|spawn_agent|send_message",
            ProviderKind.Cursor or ProviderKind.Antigravity => "Task",
            _ => null,
        };

    /// <summary>The text as one single-quoted shell word.</summary>
    internal static string Quote(string text) => "'" + text.Replace("'", "'\\''", StringComparison.Ordinal) + "'";

    /// <summary>The command object every agent's file holds; Cursor puts the matcher in it.</summary>
    internal JsonObject Handler(bool flat)
    {
        var handler = flat ? new JsonObject { ["command"] = Command } : new JsonObject { ["type"] = "command", ["command"] = Command };
        if (flat && Matcher is not null)
        {
            handler["matcher"] = Matcher;
        }

        if (TimeoutSeconds is { } seconds)
        {
            handler["timeout"] = seconds;
        }

        return handler;
    }

    /// <summary>The '{matcher?, hooks: [handler]}' group of Claude Code, Codex and Antigravity's tool events.</summary>
    internal JsonObject Group(string? fallbackMatcher = null)
    {
        var group = new JsonObject();
        if ((Matcher ?? fallbackMatcher) is { } matcher)
        {
            group["matcher"] = matcher;
        }

        group["hooks"] = new JsonArray(Handler(flat: false));
        return group;
    }
}
