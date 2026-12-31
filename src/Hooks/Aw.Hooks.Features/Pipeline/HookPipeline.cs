using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Hooks.Core.Model.HookEventKind;
using static Aw.Hooks.Core.Model.HookStage;

namespace Aw.Hooks.Features.Pipeline;

internal static class HookPipeline
{
    internal static void Register(IServiceCollection services)
    {
        _ = services.AddScoped<HookRuntime>();
        void Add(string name, HookStage stage, Func<HookEnvelope, bool> when, Func<HookCall, Task<HookDecision>> run, bool optional = false)
            => services.AddScoped<IHookHandler>(sp => new BuiltinHandler(sp.GetRequiredService<HookRuntime>(),
                sp.GetRequiredService<HookObservability>(), name, stage, when, run, optional));
        Add("winch", SideEffect, e => e.Provider == ProviderKind.Claude && e.Event is PreToolUse or Stop, c => Task.FromResult(c.Winch()));
        Add("fleet-state", SideEffect, e => e.Event is SessionStart or UserPromptSubmit or PermissionRequest or Notification or PreToolUse or PostToolUse or Stop or SessionEnd, c => Task.FromResult(c.Fleet()), optional: true);
        Add("retention", SideEffect, e => e.Event == SessionStart, c => Task.FromResult(c.Retention()));
        Add("probe-log", SideEffect, _ => true, c => Task.FromResult(c.Probe()), optional: true);
        Add("turn-origin", SideEffect, Prompt, c => Task.FromResult(c.TurnOrigin()));
        Add("record-teammate-name", SideEffect, e => Pre(e) && e.ToolName == "Agent", c => Task.FromResult(c.Teammate()));
        Add("retry-record", SideEffect, e => e.Event is PostToolUse or PostToolUseFailure, c => Task.FromResult(c.Retry()));
        Add("block-destructive", Safety, Bash, c => Task.FromResult(c.Destructive()));
        Add("block-push-main", Safety, Bash, c => c.Push());
        Add("block-worktree-add", Safety, e => Bash(e) || (Pre(e) && Tokens.OneOf(e.ToolName, "EnterWorktree", "Agent")), c => c.Worktree());
        Add("detect-secrets", Safety, Bash, c => Task.FromResult(c.Secrets()));
        Add("external-write-guard", Safety, Pre, c => c.External());
        Add("retry-gate", Safety, Pre, c => Task.FromResult(c.Retry()));
        Add("dup-script-gate", Safety, Pre, c => Task.FromResult(c.Duplicate()));
        Add("context-guard", Advisory, e => e.Event == PostToolUse, c => Task.FromResult(c.Context()), optional: true);
        Add("rtk-rewrite", Rewrite, Bash, c => Task.FromResult(c.Rewrite()));
        RegisterCli(Add);
    }

    private static void RegisterCli(Action<string, HookStage, Func<HookEnvelope, bool>, Func<HookCall, Task<HookDecision>>, bool> add)
    {
        add("git-context", Advisory, Start, c => c.GitContext(), false);
        add("judge-health", Advisory, Start, c => c.Health(), false);
        add("sindri-nudge", Advisory, Start, c => c.Nudge(), false);
        add("sindri-tasks", Advisory, Prompt, c => c.Tasks(), false);
        add("session-id-report", SideEffect, Start, c => c.Report(), false);
        add("meta-board-line", Advisory, e => e.Event is UserPromptSubmit or PostToolUse, c => c.Meta(), true);
        add("meta-lane-gate", Safety, e => e.Event is SessionStart or UserPromptSubmit or PostToolUse or Stop or AfterAgentResponse, c => c.Lane(), false);
        add("meta-outbox", SideEffect, e => e.Event == PostToolUse && e.ToolName == "SendMessage", c => c.Meta(), true);
        add("meta-stop-gate", Safety, e => e.Event == Stop, c => c.Meta(), true);
        add("done-gate", Safety, e => e.Event is Stop or SubagentStop or AfterAgentResponse, c => c.Done(), true);
        add("done-gate-annotate", Advisory, e => e.Event == PostToolUse && e.ToolName == "Agent", c => c.Annotate(), true);
        add("scope-gate", Safety, e => Pre(e) && e.ToolName == "Agent", c => c.Scope(), true);
        add("send-gate", Safety, e => Pre(e) && e.ToolName == "SendMessage", c => c.Send(), true);
        add("outbox-flush", Safety, e => e.Event is Stop or TeammateIdle, c => Task.FromResult(c.Flush()), true);
        add("subagent-start-map", SideEffect, e => e.Event == SubagentStart, c => c.MapAgent(), true);
        add("trait-check", Advisory, e => e.Event is PostToolUse or Stop, c => c.Trait(), true);
        add("prompt-sort", Advisory, Prompt, c => c.Sort(), true);
        add("evolution-agy", Advisory, e => e.Event == PreInvocation, c => c.Evolution(), true);
    }

    private static bool Pre(HookEnvelope e) => e.Event is PreToolUse or BeforeMcpExecution;
    private static bool Bash(HookEnvelope e) => Pre(e) && (e.ToolName == "Bash" || (e.ToolName is null && e.Command != null));
    private static bool Prompt(HookEnvelope e) => e.Event is UserPromptSubmit or PreInvocation;
    private static bool Start(HookEnvelope e) => e.Event == SessionStart;
}
