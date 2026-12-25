using System.Globalization;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): running failed checks again (issue 3099).</summary>
internal static partial class Labels
{
    internal const string ReviewRerunAsking = "Asking GitHub\u2026";

    /// <summary>How a run-again ended.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The words.</returns>
    internal static string ReviewRerun(ReviewRerun answer) => answer.Outcome switch
    {
        "rerun" => "The failed checks are running again.",
        "partial" => Took(answer) + " It refused the rest: " + (answer.Reason ?? "no reason given"),
        "partial-running" => Took(answer) + " The rest are in a workflow that is still running. Try again when it ends.",
        "running" => "The workflow is still running. Try again when it ends.",
        "recent" => "GitHub was asked to run them less than a minute ago. Nothing was asked now.",
        "moved" => "The pull request has new commits. No check was run again.",
        _ when answer.Reason is { } reason => "GitHub didn't run any check again: " + reason,
        _ => "GitHub didn't run any check again. Open the pull request on GitHub to run them.",
    };

    private static string Took(ReviewRerun answer) =>
        string.Create(CultureInfo.InvariantCulture, $"GitHub is running {answer.Accepted} of {answer.Asked} failed checks again.");
}
