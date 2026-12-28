using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): a review's findings on the diff (issue 6742).</summary>
internal static partial class Labels
{
    internal const string ReviewThisChange = "Review this change";

    internal const string ReviewCost = "Each review costs one model call.";

    internal const string ReviewTurnsOn = "This turns on the workflow 'Review of a pull request'. " + ReviewCost;

    internal const string ReviewRunUnread = "The review couldn't be read. Trying again.";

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

    internal static string ReviewFindingsNote(int count) => count switch
    {
        0 => string.Empty,
        1 => "1 finding",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} findings"),
    };

    internal static string ReviewMadeFor(string head) => $"Made for {head[..Math.Min(7, head.Length)]}; the pull request has newer commits.";

    // why: with files left out, no finding says nothing about them
    internal static string ReviewCount(int count, bool partly) => count switch
    {
        0 when partly => "No finding in what was read.",
        1 => "1 finding.",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} findings."),
    };

    internal static string ReviewMore(int more) => string.Create(CultureInfo.InvariantCulture, $"{more} more are not shown.");

    internal static string ReviewUnread(IEnumerable<string> files) => "Files not read: " + string.Join(", ", files) + ".";

    internal static string ReviewVerdict(string verdict, string? reason) => verdict switch
    {
        "pass" => "Verdict: pass.",
        "needsChanges" => "Verdict: needs changes.",
        _ => "Verdict: could not tell" + (reason is { } why ? ": " + why + "." : "."),
    };
}
