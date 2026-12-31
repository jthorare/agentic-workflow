namespace Aw.Hooks.Core.Model;

/// <summary>All 14 host hook events routed by 'aw-hook' (including Cursor and Antigravity event variants).</summary>
public enum HookEventKind
{
    /// <summary>Before a tool or shell command runs ('pre-tool-use').</summary>
    PreToolUse = 0,

    /// <summary>After a tool or shell command succeeds ('post-tool-use').</summary>
    PostToolUse = 1,

    /// <summary>After a tool or shell command fails ('post-tool-use-failure').</summary>
    PostToolUseFailure = 2,

    /// <summary>When the agent attempts to stop ('stop').</summary>
    Stop = 3,

    /// <summary>When a session begins ('session-start').</summary>
    SessionStart = 4,

    /// <summary>When a session ends ('session-end').</summary>
    SessionEnd = 5,

    /// <summary>When a user submits a prompt ('user-prompt-submit').</summary>
    UserPromptSubmit = 6,

    /// <summary>When a subagent starts ('subagent-start').</summary>
    SubagentStart = 7,

    /// <summary>When a subagent stops ('subagent-stop').</summary>
    SubagentStop = 8,

    /// <summary>When the host requests user permission ('permission-request').</summary>
    PermissionRequest = 9,

    /// <summary>When the host emits a notification ('notification').</summary>
    Notification = 10,

    /// <summary>When a teammate becomes idle ('teammate-idle').</summary>
    TeammateIdle = 11,

    /// <summary>Cursor's 'afterAgentResponse' event ('after-agent-response').</summary>
    AfterAgentResponse = 12,

    /// <summary>Cursor's 'beforeMCPExecution' event ('before-mcp-execution').</summary>
    BeforeMcpExecution = 13,

    /// <summary>Antigravity's 'PreInvocation' event ('pre-invocation').</summary>
    PreInvocation = 14,
}
