namespace Aw.Sindri.Core.FixProofs;

/// <summary>One step of a run as ui-evidence reports it.</summary>
/// <param name="Viewport">The window size it ran in: 'desktop' or 'phone'.</param>
/// <param name="Index">The step's place in the check, from 1.</param>
/// <param name="Action">What the step does, such as 'goto' or 'click'.</param>
/// <param name="Status">'passed', 'failed' (the step was made and its expected state didn't show) or 'broken' (the step couldn't be made).</param>
public sealed record ProofStep(string Viewport, int Index, string Action, string Status)
{
    /// <summary>Why the page the step ended on can't be judged, such as an error status; null when it can.</summary>
    public string? PageProblem { get; init; }
}
