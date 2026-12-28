using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Which callers may start a run of a workflow with a sensitive step (#4915, D7: a draft, a pushing 'run_skill' or 'run_agent', an 'open_draft_pr', a 'command_gate', 'linear_move_state' or merging 'meta_gate_run' node).
/// A person and an agent session may start any of them; only Sindri's own services are limited.
/// </summary>
public static class RunSkillStartGuard
{
    /// <summary>Why <paramref name="caller"/> may not start the run, or null when it may.</summary>
    /// <param name="spec">The revision's spec.</param>
    /// <param name="caller">The caller's class; null for an in-process start with no caller (the engine's own trigger).</param>
    /// <param name="draft">True when the revision is not the workflow's active one.</param>
    /// <param name="pushes">Whether the loaded skill block with this id pushes; an unknown id is false.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Refusal(GraphSpec spec, CallerClass? caller, bool draft, Func<string, bool> pushes)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(pushes);
        if (caller is null or CallerClass.Human or CallerClass.Session)
        {
            return null;
        }

        if (draft && DraftRefusal(spec) is { } draftRefused)
        {
            return draftRefused;
        }

        return CommandGateRefusal(spec) ?? PushingAgentRefusal(spec) ?? DraftPullRefusal(spec) ?? SkillRefusal(spec, draft, pushes);
    }

    /// <summary>Why <paramref name="caller"/> may not activate a revision with this spec, or null when it may: only a person or an agent session activates a workflow that holds a 'command_gate' node, because the engine then starts it with no caller.</summary>
    /// <param name="spec">The revision's spec.</param>
    /// <param name="caller">The caller's class; null when there is none.</param>
    /// <returns>The reason, or null.</returns>
    public static string? ActivationRefusal(GraphSpec spec, CallerClass? caller)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return caller is CallerClass.Human or CallerClass.Session || CommandGateRefusal(spec) is null ? null : "a command_gate step runs a program on this machine, so a service may not activate this workflow";
    }

    // why: a command_gate runs any program on this machine, so a service may not start a workflow that has one, active or not; the engine's own triggers (no caller), a person and an agent session may
    private static string? CommandGateRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, CommandGateBlock.TypeName, StringComparison.Ordinal))
            ? "a command_gate step runs a program on this machine, so a service may not start a run of this workflow"
            : null;

    private static string? PushingAgentRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, "run_agent", StringComparison.Ordinal) && RunAgentConfig.AllowsPush(n.Config))
            ? "a run_agent step has allowPush enabled, so a service may not start a run of this workflow"
            : null;

    // why: the block pushes a branch and opens a pull request with the owner's login, as a pushing agent step does
    private static string? DraftPullRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, OpenDraftPrBlock.TypeName, StringComparison.Ordinal))
            ? "an open_draft_pr step pushes a branch and opens a pull request, so a service may not start a run of this workflow"
            : null;

    private static string? SkillRefusal(GraphSpec spec, bool draft, Func<string, bool> pushes)
    {
        var skills = spec.Nodes.Where(static n => string.Equals(n.Type, "run_skill", StringComparison.Ordinal))
            .Select(static n => n.Config["skill"] is System.Text.Json.Nodes.JsonValue value && value.TryGetValue<string>(out var id) ? id : string.Empty)
            .ToList();
        if (skills.Count == 0)
        {
            return null;
        }

        if (draft)
        {
            return "a run_skill workflow's revision that is not active is not started by a service; activate it, or run it yourself";
        }

        return skills.FirstOrDefault(pushes) is { } pushing
            ? $"the skill block '{pushing}' pushes, so a service may not start a run of this workflow"
            : null;
    }

    private static string? DraftRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, LinearMoveStateBlock.TypeName, StringComparison.Ordinal))
            ? "a revision that is not active and moves a Linear issue (a linear_move_state step) is not started by a service; activate it, or run it yourself"
            // why: merge-run merges a pull request, so a draft that may merge waits on the human, as board_settle waits on an owner-activated revision
            : spec.Nodes.Any(static n => string.Equals(n.Type, MetaGateRunBlock.TypeName, StringComparison.Ordinal) && MetaGateRunBlock.MayMerge(n.Config))
                ? "a revision that is not active and merges a pull request (a meta_gate_run 'merge' step) is not started by a service; activate it, or run it yourself"
                : spec.Nodes.Any(static n => string.Equals(n.Type, "run_agent", StringComparison.Ordinal) && RunAgentConfig.AllowsPush(n.Config))
                    ? "a revision that is not active and pushes (a run_agent 'allowPush' step) is not started by a service; activate it, or run it yourself"
                    : null;
}
