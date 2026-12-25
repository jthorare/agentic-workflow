namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>How a run says it ended, beside its status.</summary>
/// <param name="Kind">'done', 'stopped' or 'nothing'; a newer Sindri may say another word.</param>
/// <param name="Text">One sentence a workflow or an agent wrote.</param>
/// <param name="By">'person', 'session' or 'workflow'.</param>
internal sealed record RunOutcomeView(string Kind, string Text, string By)
{
    /// <summary>True when a run with <paramref name="status"/> succeeded and still says the work was not done; a word this build doesn't know counts too.</summary>
    /// <param name="status">The run's status.</param>
    /// <returns>Whether the run is not drawn as done.</returns>
    internal bool Undone(string status) =>
        string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase) && !string.Equals(Kind, "done", StringComparison.Ordinal);
}
