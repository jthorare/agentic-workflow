using Aw.Sindri.Contracts.Workflows;
namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>Client-side interpretation of RunOutcomeView.</summary>
internal static class RunOutcomeViewExtensions
{
    extension(RunOutcomeView value)
    {
        /// <summary>True when a run with <paramref name="status"/> succeeded and still says the work was not done; a word this build doesn't know counts too.</summary>
        /// <param name="status">The run's status.</param>
        /// <returns>Whether the run is not drawn as done.</returns>
        internal bool Undone(string status) => RunOutcomeView.EndedWord(status, value.Kind) is not null;

        /// <summary>The one rule of the card, the run page and the runs lists: the word of a run that succeeded and did not do the work, else null.</summary>
        /// <param name="status">The run's status.</param>
        /// <param name="word">How the run says it ended: the outcome's kind, or a list row's word; null when it says nothing.</param>
        /// <returns><paramref name="word"/> when the run is not drawn as done, else null.</returns>
        internal static string? EndedWord(string status, string? word) =>
            string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase) && !string.Equals(word, "done", StringComparison.Ordinal) ? word : null;
    }

}
