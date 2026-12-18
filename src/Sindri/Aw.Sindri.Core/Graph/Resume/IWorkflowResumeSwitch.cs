namespace Aw.Sindri.Core.Graph.Resume;

/// <summary>
/// The environment off switch for exact-once workflow resume (issue 5252): AW_SINDRI_NO_WORKFLOW_RESUME=1 turns it off with zero config required by default.
/// Turning it off refuses new resume intents and pauses reconciliation while leaving existing board cards, decisions, and history untouched.
/// </summary>
public interface IWorkflowResumeSwitch
{
    /// <summary>Gets a value indicating whether exact-once workflow resume is turned off.</summary>
    public bool Off { get; }
}
