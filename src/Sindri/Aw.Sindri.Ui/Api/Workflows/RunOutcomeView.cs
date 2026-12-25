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
    internal bool Undone(string status) => EndedWord(status, Kind) is not null;

    /// <summary>The one rule of the card, the run page and the runs lists: the word of a run that succeeded and did not do the work, else null.</summary>
    /// <param name="status">The run's status.</param>
    /// <param name="word">How the run says it ended: the outcome's kind, or a list row's word; null when it says nothing.</param>
    /// <returns><paramref name="word"/> when the run is not drawn as done, else null.</returns>
    internal static string? EndedWord(string status, string? word) =>
        string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase) && !string.Equals(word, "done", StringComparison.Ordinal) ? word : null;
}
