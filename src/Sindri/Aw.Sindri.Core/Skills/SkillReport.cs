namespace Aw.Sindri.Core.Skills;

/// <summary>
/// The 'report' object a result file may carry under 'run_skill' 'reportVersion: 1': the agent's own statement of how the step ended when there is no pull request to show it.
/// The host binds it to the launch, run and step (the launch's own result file and the node run that reads it); the agent names none of them.
/// </summary>
/// <param name="Kind">'done', 'waiting', 'blocked' or 'ready_local'.</param>
/// <param name="Summary">One line: what was found, or why the step stopped.</param>
/// <param name="Question">The owner question of a 'waiting' report.</param>
/// <param name="NextAction">What has to happen before a 'blocked' step can go on.</param>
/// <param name="Branch">The branch of a 'ready_local' report, as the agent claims it.</param>
/// <param name="Commit">The full commit of a 'ready_local' report, as the agent claims it.</param>
public sealed record SkillReport(string Kind, string Summary, string? Question = null, string? NextAction = null, string? Branch = null, string? Commit = null)
{
    /// <summary>The only 'reportVersion' a 'run_skill' node may name.</summary>
    public const int Version = 1;

    /// <summary>Completed work that needs no code.</summary>
    public const string Done = "done";

    /// <summary>The step waits for the owner's decision.</summary>
    public const string Waiting = "waiting";

    /// <summary>The step can't go on until something outside it changes.</summary>
    public const string Blocked = "blocked";

    /// <summary>A local change is committed and waits for publication.</summary>
    public const string ReadyLocal = "ready_local";

    /// <summary>The node outcome of a 'done' report: not one of the block's outcomes, so no edge after the node runs.</summary>
    public const string NoCodeOutcome = "no_code";
}
