using Aw.Hooks.Core.Model;
using static Aw.Hooks.Core.Model.HookEventKind;
using static Aw.Hooks.Core.Model.HookStage;

namespace Aw.Hooks.Features.Protocol.Pipeline;

internal static class HookPipeline
{
    internal delegate void RegisterHandler(string name, HookStage stage, Func<HookEnvelope, bool> when,
        Func<HookCall, Task<HookDecision>> run, bool optional = false);

    internal static void Register(RegisterHandler add)
    {
        add("winch", SideEffect, e => e.Provider == ProviderKind.Claude && e.Event is PreToolUse or Stop, c => Task.FromResult(c.Winch()));
        add("fleet-state", SideEffect,
            e => Prompt(e) || e.Event is SessionStart or PermissionRequest or Notification or PreToolUse or PostToolUse or Stop or SessionEnd,
            c => Task.FromResult(c.Fleet()), optional: true);
        add("retention", SideEffect, e => e.Event == SessionStart, c => Task.FromResult(c.Retention()));
        add("probe-log", SideEffect, _ => true, c => Task.FromResult(c.Probe()), optional: true);
        add("turn-origin", SideEffect, Prompt, c => Task.FromResult(c.TurnOrigin()));
        add("record-teammate-name", SideEffect, e => Pre(e) && e.ToolName == "Agent", c => Task.FromResult(c.Teammate()));
        add("retry-record", SideEffect, e => e.Event is PostToolUse or PostToolUseFailure, c => Task.FromResult(c.Retry()));
        add("block-destructive", Safety, Bash, c => Task.FromResult(c.Destructive()));
        add("block-push-main", Safety, Bash, c => c.Push());
        add("block-worktree-add", Safety, e => Bash(e) || (Pre(e) && Tokens.OneOf(e.ToolName, "EnterWorktree", "Agent")), c => c.Worktree());
        add("detect-secrets", Safety, Bash, c => Task.FromResult(c.Secrets()));
        add("external-write-guard", Safety, Pre, c => c.External());
        add("retry-gate", Safety, Pre, c => Task.FromResult(c.Retry()));
        add("dup-script-gate", Safety, Pre, c => Task.FromResult(c.Duplicate()));
        add("context-guard", Advisory, e => e.Event == PostToolUse, c => c.Context(), optional: true);
        add("heavy-nudge", Advisory, Bash, c => Task.FromResult(c.Heavy()));
        add("rtk-rewrite", Rewrite, Bash, c => Task.FromResult(c.Rewrite()));
        RegisterCli(add);
    }

    private static void RegisterCli(RegisterHandler add)
    {
        add("git-context", Advisory, Start, c => c.GitContext());
        add("judge-health", Advisory, Start, c => c.Health());
        add("sindri-nudge", Advisory, Start, c => c.Nudge());
        add("sindri-tasks", Advisory, Prompt, c => c.Tasks());
        add("session-id-report", SideEffect, Start, c => c.Report());
        add("meta-board-line", Advisory, e => e.Event is UserPromptSubmit or PostToolUse, c => c.Meta(), optional: true);
        add("meta-lane-gate", Safety, e => e.Event is SessionStart or UserPromptSubmit or PostToolUse or Stop or AfterAgentResponse, c => c.Lane());
        add("meta-outbox", SideEffect, e => e.Event == PostToolUse && e.ToolName == "SendMessage", c => c.Meta(), optional: true);
        add("meta-stop-gate", Safety, e => e.Event == Stop, c => c.Meta(), optional: true);
        add("done-gate", Safety, e => e.Event is Stop or SubagentStop or AfterAgentResponse, c => c.Done(), optional: true);
        add("done-gate-annotate", Advisory, e => e.Event == PostToolUse && (e.ToolName == null || e.ToolName == "Agent"), c => c.Annotate(), optional: true);
        add("scope-gate", Safety, e => e.ToolName == "Agent" && (Pre(e) || e.Event == SubagentStart), c => c.Scope(), optional: true);
        add("send-gate", Safety, e => Pre(e) && e.ToolName == "SendMessage", c => c.Send(), optional: true);
        add("outbox-flush", Safety, e => e.Event is Stop or TeammateIdle, c => Task.FromResult(c.Flush()), optional: true);
        add("subagent-start-map", SideEffect, e => e.Event == SubagentStart, c => c.MapAgent(), optional: true);
        add("trait-check", Advisory, e => e.Event is PostToolUse or Stop, c => c.Trait(), optional: true);
        add("prompt-sort", Advisory, Prompt, c => c.Sort(), optional: true);
        add("evolution-agy", Advisory, e => e.Provider == ProviderKind.Antigravity && e.Event == PostToolUse, c => c.Evolution(), optional: true);
    }

    private static bool Pre(HookEnvelope e) => e.Event is PreToolUse or BeforeMcpExecution;
    private static bool Bash(HookEnvelope e) => Pre(e) && (e.ToolName == "Bash" || (e.ToolName is null && e.Command != null));
    private static bool Prompt(HookEnvelope e) => e.Event is UserPromptSubmit or PreInvocation;
    private static bool Start(HookEnvelope e) => e.Event == SessionStart;
}
