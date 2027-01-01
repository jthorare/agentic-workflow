namespace Aw.Hooks.Core.Model;

/// <summary>CLI slug and canonical Claude wire name conversions for <see cref="HookEventKind"/>.</summary>
public static class HookEventKindNames
{
    private static readonly Dictionary<string, HookEventKind> _cliMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pre-tool-use"] = HookEventKind.PreToolUse,
        ["post-tool-use"] = HookEventKind.PostToolUse,
        ["post-tool-use-failure"] = HookEventKind.PostToolUseFailure,
        ["stop"] = HookEventKind.Stop,
        ["session-start"] = HookEventKind.SessionStart,
        ["session-end"] = HookEventKind.SessionEnd,
        ["user-prompt-submit"] = HookEventKind.UserPromptSubmit,
        ["subagent-start"] = HookEventKind.SubagentStart,
        ["subagent-stop"] = HookEventKind.SubagentStop,
        ["permission-request"] = HookEventKind.PermissionRequest,
        ["notification"] = HookEventKind.Notification,
        ["teammate-idle"] = HookEventKind.TeammateIdle,
        ["after-agent-response"] = HookEventKind.AfterAgentResponse,
        ["before-mcp-execution"] = HookEventKind.BeforeMcpExecution,
        ["pre-invocation"] = HookEventKind.PreInvocation,
    };

    private static readonly Dictionary<string, HookEventKind> _wireMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PreToolUse"] = HookEventKind.PreToolUse,
        ["beforeShellExecution"] = HookEventKind.PreToolUse,
        ["beforeReadFile"] = HookEventKind.PreToolUse,
        ["beforeTabFileRead"] = HookEventKind.PreToolUse,
        ["beforeMCPExecution"] = HookEventKind.BeforeMcpExecution,
        ["PostToolUse"] = HookEventKind.PostToolUse,
        ["afterMCPExecution"] = HookEventKind.PostToolUse,
        ["PostToolUseFailure"] = HookEventKind.PostToolUseFailure,
        ["Stop"] = HookEventKind.Stop,
        ["SessionStart"] = HookEventKind.SessionStart,
        ["SessionEnd"] = HookEventKind.SessionEnd,
        ["UserPromptSubmit"] = HookEventKind.UserPromptSubmit,
        ["beforeSubmitPrompt"] = HookEventKind.UserPromptSubmit,
        ["SubagentStart"] = HookEventKind.SubagentStart,
        ["SubagentStop"] = HookEventKind.SubagentStop,
        ["PermissionRequest"] = HookEventKind.PermissionRequest,
        ["Notification"] = HookEventKind.Notification,
        ["TeammateIdle"] = HookEventKind.TeammateIdle,
        ["AfterAgentResponse"] = HookEventKind.AfterAgentResponse,
        ["PreInvocation"] = HookEventKind.PreInvocation,
    };

    /// <summary>Tries to parse a CLI verb slug (e.g. 'pre-tool-use').</summary>
    /// <param name="slug">The CLI argument.</param>
    /// <param name="kind">The parsed event kind.</param>
    /// <returns>True when matched.</returns>
    public static bool TryParseCliSlug(string? slug, out HookEventKind kind)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            kind = default;
            return false;
        }

        return _cliMap.TryGetValue(slug.Trim(), out kind);
    }

    /// <summary>Tries to parse either a CLI slug or a provider wire event name.</summary>
    /// <param name="name">The event name.</param>
    /// <param name="kind">The parsed event kind.</param>
    /// <returns>True when matched.</returns>
    public static bool TryParseAny(string? name, out HookEventKind kind)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            kind = default;
            return false;
        }

        var trimmed = name.Trim();
        return _cliMap.TryGetValue(trimmed, out kind) || _wireMap.TryGetValue(trimmed, out kind);
    }

    /// <summary>Returns the CLI verb of <paramref name="kind"/> (e.g. 'pre-tool-use').</summary>
    /// <param name="kind">The event kind.</param>
    /// <returns>The verb <see cref="TryParseCliSlug"/> reads back.</returns>
    public static string ToCliSlug(HookEventKind kind) => _cliMap.First(pair => pair.Value == kind).Key;

    /// <summary>Returns the canonical Claude-protocol 'hook_event_name' for <paramref name="kind"/>.</summary>
    /// <param name="kind">The event kind.</param>
    /// <returns>The canonical wire name.</returns>
    public static string ToCanonicalName(HookEventKind kind) => kind switch
    {
        HookEventKind.PreToolUse => "PreToolUse",
        HookEventKind.BeforeMcpExecution => "PreToolUse",
        HookEventKind.PostToolUse => "PostToolUse",
        HookEventKind.PostToolUseFailure => "PostToolUseFailure",
        HookEventKind.Stop => "Stop",
        HookEventKind.SessionStart => "SessionStart",
        HookEventKind.SessionEnd => "SessionEnd",
        HookEventKind.UserPromptSubmit => "UserPromptSubmit",
        HookEventKind.PreInvocation => "UserPromptSubmit",
        HookEventKind.SubagentStart => "SubagentStart",
        HookEventKind.SubagentStop => "SubagentStop",
        HookEventKind.PermissionRequest => "PermissionRequest",
        HookEventKind.Notification => "Notification",
        HookEventKind.TeammateIdle => "TeammateIdle",
        HookEventKind.AfterAgentResponse => "AfterAgentResponse",
        _ => "PreToolUse",
    };

    /// <summary>Returns the default raw provider event name for a CLI slug when stdin omitted one.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="kind">The event kind.</param>
    /// <returns>The provider-native event name.</returns>
    public static string ToProviderEventName(ProviderKind provider, HookEventKind kind) => provider switch
    {
        ProviderKind.Cursor => ToCursorEventName(kind),
        ProviderKind.Antigravity => kind == HookEventKind.PreInvocation ? "PreInvocation" : ToCanonicalName(kind),
        ProviderKind.Claude or ProviderKind.Codex => ToCanonicalName(kind),
        _ => ToCanonicalName(kind),
    };

    private static string ToCursorEventName(HookEventKind kind) => kind switch
    {
        HookEventKind.PreToolUse => "preToolUse",
        HookEventKind.BeforeMcpExecution => "beforeMCPExecution",
        HookEventKind.PostToolUse => "postToolUse",
        HookEventKind.PostToolUseFailure => "postToolUseFailure",
        HookEventKind.Stop => "stop",
        HookEventKind.SessionStart => "sessionStart",
        HookEventKind.SessionEnd => "sessionEnd",
        HookEventKind.UserPromptSubmit => "beforeSubmitPrompt",
        HookEventKind.SubagentStart => "subagentStart",
        HookEventKind.SubagentStop => "subagentStop",
        HookEventKind.AfterAgentResponse => "afterAgentResponse",
        HookEventKind.PermissionRequest or HookEventKind.Notification or HookEventKind.TeammateIdle or HookEventKind.PreInvocation => ToCanonicalName(kind),
        _ => ToCanonicalName(kind),
    };
}
