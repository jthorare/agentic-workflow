namespace Aw.Sindri.Core.Graph.Runs;

/// <summary>How a run says it ended (its 'run_outcome' step), beside its status.</summary>
/// <param name="Kind">'done', 'stopped' or 'nothing'; another word of a stored run is served as it is.</param>
/// <param name="Text">One sentence, redacted and cut; a workflow or an agent wrote it.</param>
/// <param name="By">'person', 'session' or 'workflow', never a name.</param>
public sealed record RunOutcome(string Kind, string Text, string By)
{
    /// <summary>Whether the run says the work was done. A word this build doesn't know never counts as done.</summary>
    /// <returns>True for 'done' only.</returns>
    public bool SaysDone() => string.Equals(Kind, "done", StringComparison.Ordinal);
}
