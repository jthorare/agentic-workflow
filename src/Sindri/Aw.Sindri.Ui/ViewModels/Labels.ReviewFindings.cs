using System.Globalization;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): a review's findings on the diff (issue 6742).</summary>
internal static partial class Labels
{
    internal const string ReviewThisChange = "Review this change";

    internal const string ReviewTurnsOn = "This turns on the workflow 'Review of a pull request'. Each review costs one model call.";

    internal const string ReviewRunRunning = "The review is running. Its findings show here when it ends.";

    internal static string ReviewSeverity(string severity) => severity switch
    {
        "blocking" => "Blocking",
        "suggestion" => "Suggestion",
        _ => "Issue",
    };

    internal static string ReviewFindingName(string severity, string place, string reason) =>
        place.Length > 0 ? $"{severity} finding, {place}: {reason}" : $"{severity} finding: {reason}";

    /// <summary>A run that ended without a result to show.</summary>
    internal static string ReviewRunEnded(string status, string? error) => status switch
    {
        "cancelled" => "The review was cancelled.",
        "succeeded" => "The review ended, but its result can't be shown here. Open the run in Workflows.",
        _ => "The review failed: " + (error ?? "no reason was given"),
    };

    /// <summary>The verdict, the number of findings, and what was not read.</summary>
    internal static string ReviewRunDone(ReviewRunResult result, bool current)
    {
        var count = result.Findings.Count;
        var parts = new List<string>
        {
            current ? Verdict(result) : string.Create(CultureInfo.InvariantCulture, $"Made for {result.Head[..Math.Min(7, result.Head.Length)]}; the pull request has newer commits."),
            Count(count, partly: result.More > 0 || result.Unread.Count > 0),
        };
        if (result.More > 0)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"{result.More} more are not shown."));
        }

        if (result.Unread.Count > 0)
        {
            parts.Add("Files not read: " + string.Join(", ", result.Unread) + ".");
        }

        return string.Join(' ', parts);
    }

    // why: with files left out, no finding says nothing about them
    private static string Count(int count, bool partly) => count switch
    {
        0 when partly => "No finding in what was read.",
        1 => "1 finding.",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} findings."),
    };

    private static string Verdict(ReviewRunResult result) => result.Verdict switch
    {
        "pass" => "Verdict: pass.",
        "needsChanges" => "Verdict: needs changes.",
        _ => "Verdict: could not tell" + (result.Reason is { } why ? ": " + why + "." : "."),
    };
}
