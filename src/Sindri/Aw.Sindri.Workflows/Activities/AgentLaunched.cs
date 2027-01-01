using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What 'LaunchAgentStep' returns: the session is up (its worktree and the commit it started at), or the launch failed and what the engine does with it.</summary>
/// <param name="Worktree">The run's worktree; null when the launch failed.</param>
/// <param name="StartHead">The worktree's HEAD when the session started, which the diff signal measures from; null when it couldn't be read (the signal is then not measured) or the launch failed.</param>
/// <param name="Failure">Why it did not start, and whether that parks or fails the Step; null when it started.</param>
/// <param name="Model">The model the launch asked for (model-pick spec 5); null runs the agent's default. The workflow keeps it so a later Step can name "the drafter's model".</param>
/// <param name="CanEscalate">True when a stronger model is still allowed inside the pin and cap and the Step reads no 'fact:workspace' (spec 7.1).</param>
/// <param name="Waiting">True when the session cap was still reached at the end of the activity's slice: nothing was started or recorded, and the workflow launches again.</param>
/// <param name="Agent">The launcher agent the session runs on (#1269); the workflow copies it, with <paramref name="Model"/>, onto the Step's completion. Null when the launch failed and in a history recorded before the field.</param>
/// <param name="RunDirectory">The Step's run directory the launcher made (StartedLaunch.RunDirectory, copied, never recomputed); recovery reads its outputs there. Null for a run launched before the field and for a launch with none: recovery then reads the worktree.</param>
/// <param name="Skill">What the watch of a skill block's session is given (skill flows spec §3.3); null for every other Step.</param>
/// <param name="WaitText">What a start that waits for memory says on the node; null for every other answer.</param>
internal sealed record AgentLaunched(string? Worktree, string? StartHead, AgentLaunchFailure? Failure, string? Model = null, bool CanEscalate = false, bool Waiting = false, string? Agent = null, string? RunDirectory = null, SkillWatch? Skill = null, string? WaitText = null)
{
    /// <summary>Whether the start still waits: the slice ended (null, or the launcher's resource wait).</summary>
    public static bool Waits([System.Diagnostics.CodeAnalysis.NotNullWhen(false)] LaunchResult? result) => result is null || (result is FailedLaunch held && SandboxCodes.KindOf(held.Error.Code) == LaunchCodeKind.ResourceWait);

    /// <summary>The answer for a start that still waits: nothing is recorded, the workflow asks again. A memory wait and a wait for a card's agent keep their sentence for the node.</summary>
    public static AgentLaunched StillWaiting(FailedLaunch? held) =>
        new(Worktree: null, StartHead: null, Failure: null, Waiting: true, WaitText: held?.Error.Message is { } text && (text.StartsWith(MemoryWaits.Sentence, StringComparison.Ordinal) || text.StartsWith(CardWaits.Sentence, StringComparison.Ordinal)) ? text : null);
}
