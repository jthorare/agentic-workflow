using Aw.Hooks.Core.Ids;

namespace Aw.Hooks.Core.Model;

/// <summary>
/// Provider-normalized hook invocation envelope (canonical Claude hook protocol shape).
/// </summary>
public sealed record HookEnvelope
{
    /// <summary>Originating agent host provider.</summary>
    public required ProviderKind Provider { get; init; }

    /// <summary>Normalized hook event kind.</summary>
    public required HookEventKind Event { get; init; }

    /// <summary>Original event name reported by the provider (used for provider-specific output encoding).</summary>
    public required string RawEventName { get; init; }

    /// <summary>Unmodified Claude payload for forwarding to the outbox recorder.</summary>
    public string? OriginalClaudePayload { get; init; }

    /// <summary>Canonical Claude-protocol JSON payload (with 'session_id' and 'hook_event_name' first).</summary>
    public required string CanonicalJson { get; init; }

    /// <summary>Validated session identifier when present and conforming to <see cref="SafeId"/>.</summary>
    public SafeId? SessionId { get; init; }

    /// <summary>Session working directory, resolved across provider fields.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Canonical tool name (e.g. 'Bash', 'Agent', 'mcp__server__tool').</summary>
    public string? ToolName { get; init; }

    /// <summary>Original provider tool name before normalization (e.g. 'run_command', 'exec_command').</summary>
    public string? OriginalToolName { get; init; }

    /// <summary>Extracted shell command for 'Bash' tool calls.</summary>
    public string? Command { get; init; }

    /// <summary>Raw original 'tool_input' JSON object from the host, used for Cursor 'updated_input' merging.</summary>
    public string? RawOriginalToolInputJson { get; init; }

    /// <summary>True when a Codex/Cursor shell 'PostToolUse' reported a non-zero exit code.</summary>
    public bool ToolFailed { get; init; }

    /// <summary>Error text on tool failure events.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>True when the host indicated a user interrupt on tool failure.</summary>
    public bool IsInterrupt { get; init; }

    /// <summary>User prompt text on prompt-submission events.</summary>
    public string? Prompt { get; init; }

    /// <summary>Last assistant response text on Stop / AfterAgentResponse events.</summary>
    public string? LastAssistantMessage { get; init; }

    /// <summary>True when a Stop/SubagentStop hook is already active (loop guard).</summary>
    public bool StopHookActive { get; init; }

    /// <summary>Transcript path when applicable (null when dropped for provider compatibility).</summary>
    public string? TranscriptPath { get; init; }

    /// <summary>True when forwarding 'updatedInput' rewrites is safe for this host payload shape.</summary>
    public bool RewriteAllowed { get; init; } = true;

    /// <summary>True when the provider event should short-circuit without running handlers (e.g. Antigravity 'invocationNum &gt; 0').</summary>
    public bool ShortCircuit { get; init; }

    /// <summary>True when stdin was empty or unparsable and an input fail-open row was already logged.</summary>
    public bool InputFailOpenLogged { get; init; }
}
