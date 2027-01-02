namespace Aw.Sindri.Core.Workflow.Engine.Runtime;

/// <summary>Whether an agent Step's session is still running, as the watch sees it (engine P8 D3): live, or ended by an exit or a lost heartbeat.</summary>
/// <param name="EndedAs">How the session ended, or null while it runs.</param>
/// <param name="ExitCode">The agent's exit code for an exit, otherwise null.</param>
/// <param name="Detail">Why the engine ended the session, as one scrubbed line (a refused report), otherwise null; the failed Step carries it. Absent from a result recorded before it existed.</param>
/// <param name="Refused">True when <paramref name="Detail"/> is the text of a refused report (model-pick spec 7.1: the failure is "refused", not a crash).</param>
/// <param name="Limit">Which limit killed the session, for <see cref="AgentSessionEnd.Limit"/>, otherwise null.</param>
/// <param name="FoundEnded">True when the watch's first poll already found the session ended: it ended before the watch began (during a park or a takeover that kept the session, or while no watch ran). Absent from a result recorded before it existed.</param>
/// <param name="Skill">A skill block's finished result, read from its result file at a turn end (skill flows spec §3.3): the run completes from it as 'agent:result'. Null for every other watch.</param>
/// <param name="SkillFailure">'SND-SKILL-00x: &lt;sentence&gt;' when a skill block's result is a block-author bug (an unmapped verdict, a missing or bad output): the Step fails with it. Null otherwise.</param>
/// <param name="Terminal">The last lines of the failed agent's terminal, untrusted text (issue 6168); null when none.</param>
public sealed record AgentSessionState(AgentSessionEnd? EndedAs = null, int? ExitCode = null, string? Detail = null, bool Refused = false, AgentSessionLimit? Limit = null, bool FoundEnded = false, SkillFinished? Skill = null, string? SkillFailure = null, string? Terminal = null)
{
    /// <summary>The session has not ended.</summary>
    public static AgentSessionState Live { get; } = new();

    /// <summary>
    /// The agent and model a person picked for the next session, when the session is closed to continue on another one. Absent from a
    /// result recorded before it existed.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Launch.SwitchPick? Pick { get; init; }

    /// <summary>Whether the session is still running.</summary>
    public bool IsLive => EndedAs is null;
}
