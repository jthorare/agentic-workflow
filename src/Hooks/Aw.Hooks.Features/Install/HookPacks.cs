using Aw.Hooks.Core.Model;

namespace Aw.Hooks.Features.Install;

/// <summary>Which built-in handler runs on which event of each agent, and the pack that turns it on. The event mapping's one source (docs/csharp/hooks.md).</summary>
internal static class HookPacks
{
    internal const string Probe = "probe";
    internal const string ProbeHandler = "probe-log";

    /// <summary>Not a handler: Claude Code's own PermissionRequest answer, a plain jq command.</summary>
    internal const string Permission = "bash-permission";

    /// <summary>One handler with its native events per agent, separated by blanks; empty when that agent has no such event.</summary>
    internal sealed record Row(string Pack, string Handler, string Claude, string Codex = "", string Cursor = "", string Antigravity = "")
    {
        internal string[] Events(ProviderKind provider) => (provider switch
        {
            ProviderKind.Claude => Claude,
            ProviderKind.Codex => Codex,
            ProviderKind.Cursor => Cursor,
            ProviderKind.Antigravity => Antigravity,
            _ => "",
        }).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    // Cursor runs a shell call through beforeShellExecution and preToolUse. Each handler is on one of them, so it sees the call once.
    internal static IReadOnlyList<Row> Rows { get; } =
    [
        new("safety", "block-destructive", "PreToolUse", "PreToolUse", "beforeShellExecution", "PreToolUse"),
        new("safety", "block-push-main", "PreToolUse", "PreToolUse", "beforeShellExecution", "PreToolUse"),
        new("safety", "rtk-rewrite", "PreToolUse", "PreToolUse", "preToolUse", "PreToolUse"),
        new("safety", "heavy-nudge", "PreToolUse", "PreToolUse", "preToolUse"),
        new("safety", "git-context", "SessionStart", "SessionStart", "sessionStart", "SessionStart"),
        new("safety", "retention", "SessionStart", "SessionStart", "sessionStart", "SessionStart"),
        new("safety", "winch", "PreToolUse Stop"),
        new("safety", Permission, "PermissionRequest"),
        new("safety", "evolution-agy", "", Antigravity: "PostToolUse"),
        new("worktree", "block-worktree-add", "PreToolUse", "PreToolUse", "beforeShellExecution", "PreToolUse"),
        new("secrets", "detect-secrets", "PreToolUse", "PreToolUse", "beforeShellExecution", "PreToolUse"),
        new("retry", "retry-gate", "PreToolUse", "PreToolUse", "preToolUse"),
        new("retry", "retry-record", "PostToolUseFailure PostToolUse", "PostToolUse", "postToolUseFailure postToolUse"),
        new("retry", "dup-script-gate", "PreToolUse", "PreToolUse", "preToolUse"),
        new("fleet", "fleet-state", "SessionStart UserPromptSubmit PermissionRequest Notification PreToolUse PostToolUse Stop SessionEnd",
            "SessionStart UserPromptSubmit PermissionRequest PostToolUse Stop",
            "sessionStart beforeSubmitPrompt postToolUse stop sessionEnd", "SessionStart PreInvocation PostToolUse Stop"),
        new("judge", "judge-health", "SessionStart", "SessionStart", "sessionStart", "SessionStart"),
        new("judge", "prompt-sort", "UserPromptSubmit", "UserPromptSubmit"),
        new("judge", "done-gate", "Stop", "Stop", "stop", "Stop"),
        new("judge", "done-gate-annotate", "PostToolUse"),
        new("judge", "external-write-guard", "PreToolUse", "PreToolUse", "beforeShellExecution beforeMCPExecution", "PreToolUse"),
        new("judge", "turn-origin", "UserPromptSubmit", "UserPromptSubmit", "beforeSubmitPrompt", "PreInvocation"),
        new("judge", "context-guard", "PostToolUse", "PostToolUse"),
        new("judge", "send-gate", "PreToolUse"),
        new("judge", "record-teammate-name", "PreToolUse"),
        new("judge", "outbox-flush", "Stop TeammateIdle"),
        new("sindri", "sindri-nudge", "SessionStart", "SessionStart", "sessionStart", "SessionStart"),
        new("sindri", "sindri-tasks", "UserPromptSubmit", "UserPromptSubmit"),
        new("scope-gate", "scope-gate", "PreToolUse", "PreToolUse", "subagentStart"),
        new("scope-gate", "subagent-start-map", "SubagentStart", "SubagentStart"),
        new("trait-check", "trait-check", "PostToolUse Stop", "PostToolUse Stop", "postToolUse stop"),
        new("meta", "meta-stop-gate", "Stop"),
        new("meta", "meta-outbox", "PostToolUse"),
        new("meta", "meta-board-line", "UserPromptSubmit PostToolUse"),
        new("meta", "session-id-report", "", "SessionStart", "sessionStart"),
        new("meta", "meta-lane-gate", "", "UserPromptSubmit Stop", "sessionStart postToolUse afterAgentResponse stop"),
        new(Probe, ProbeHandler,
            "UserPromptSubmit Stop SubagentStop TeammateIdle SubagentStart PermissionRequest Notification SessionStart SessionEnd "
            + "PreToolUse PostToolUse",
            "UserPromptSubmit Stop SubagentStop SubagentStart PreToolUse PostToolUse",
            "beforeSubmitPrompt stop subagentStop subagentStart preToolUse postToolUse"),
    ];

    private static readonly string[] _alone = [ProbeHandler, Permission];

    /// <summary>Installed when no pack is named. The others are opt-in.</summary>
    internal static IReadOnlyList<string> Defaults { get; } = ["safety", "worktree", "secrets", "retry", "fleet", "judge", "sindri"];

    internal static IReadOnlyList<string> Names { get; } = [.. Rows.Select(static r => r.Pack).Distinct(StringComparer.Ordinal)];

    internal static IEnumerable<string> Handlers(IEnumerable<string> packs) =>
        Rows.Where(r => packs.Contains(r.Pack, StringComparer.Ordinal)).Select(static r => r.Handler);

    /// <summary>The entries an agent's configuration holds for these handlers: one per event, and the probe apart because only it has a matcher.</summary>
    internal static IReadOnlyList<HookEntry> Entries(ProviderKind provider, IReadOnlySet<string> handlers, string binary) =>
        [.. Rows.Where(r => handlers.Contains(r.Handler))
            .SelectMany(r => r.Events(provider).Select(e => (Event: e, r.Handler)))
            .GroupBy(static x => (x.Event, Alone: _alone.Contains(x.Handler, StringComparer.Ordinal) ? x.Handler : null))
            .Select(g => HookEntry.Create(provider, g.Key.Event, [.. g.Select(static x => x.Handler).Order(StringComparer.Ordinal)], binary))];
}
