using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>
/// Who may start a run whose spec holds a 'run_skill' node (#4915, D7): only the human may start one on a revision that is not the active one (a draft nobody activated), or one whose skill block
/// pushes. An agent session or a service may still run the active revision of a workflow whose skills never push.
/// The draft rule also holds for a 'linear_move_state' node (boards spec REQ-9): the step writes to Linear as the workflow, so a draft that a session wrote itself must not be its way around the
/// Linear write grant. The same draft rule holds for a 'meta_gate_run' node that may merge (D12): only the human starts a draft that runs aw-meta merge-run; an active revision is one the owner activated.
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
        if (caller is null or CallerClass.Human)
        {
            return null;
        }

        if (draft && DraftRefusal(spec) is { } draftRefused)
        {
            return draftRefused;
        }

        return CommandGateRefusal(spec) ?? PushingAgentRefusal(spec) ?? SkillRefusal(spec, draft, pushes);
    }

    /// <summary>Why <paramref name="caller"/> may not activate a revision with this spec, or null when it may: only the human activates a workflow that holds a 'command_gate' node, because the engine then starts it with no caller.</summary>
    /// <param name="spec">The revision's spec.</param>
    /// <param name="caller">The caller's class; null when there is none.</param>
    /// <returns>The reason, or null.</returns>
    public static string? ActivationRefusal(GraphSpec spec, CallerClass? caller)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return caller is CallerClass.Human || CommandGateRefusal(spec) is null ? null : "a command_gate step runs a program on this machine, so only you may activate this workflow";
    }

    // why: a command_gate runs any program on this machine, so a session may not start a workflow that has one, active or not; the engine's own triggers (no caller) and the human still may
    private static string? CommandGateRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, CommandGateBlock.TypeName, StringComparison.Ordinal))
            ? "a command_gate step runs a program on this machine, so only you may start a run of this workflow"
            : null;

    private static string? PushingAgentRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, "run_agent", StringComparison.Ordinal) && RunAgentConfig.AllowsPush(n.Config))
            ? "a run_agent step has allowPush enabled, so only you may start a run of this workflow"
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
            return "a run_skill workflow's revision that is not active runs only when you start it; activate it, or run it yourself";
        }

        return skills.FirstOrDefault(pushes) is { } pushing
            ? $"the skill block '{pushing}' pushes, so only you may start a run of this workflow"
            : null;
    }

    private static string? DraftRefusal(GraphSpec spec) =>
        spec.Nodes.Any(static n => string.Equals(n.Type, LinearMoveStateBlock.TypeName, StringComparison.Ordinal))
            ? "a revision that is not active and moves a Linear issue (a linear_move_state step) runs only when you start it; activate it, or run it yourself"
            // why: merge-run merges a pull request, so a draft that may merge waits on the human, as board_settle waits on an owner-activated revision
            : spec.Nodes.Any(static n => string.Equals(n.Type, MetaGateRunBlock.TypeName, StringComparison.Ordinal) && MetaGateRunBlock.MayMerge(n.Config))
                ? "a revision that is not active and merges a pull request (a meta_gate_run 'merge' step) runs only when you start it; activate it, or run it yourself"
                : spec.Nodes.Any(static n => string.Equals(n.Type, "run_agent", StringComparison.Ordinal) && RunAgentConfig.AllowsPush(n.Config))
                    ? "a revision that is not active and pushes (a run_agent 'allowPush' step) runs only when you start it; activate it, or run it yourself"
                    : null;
}
