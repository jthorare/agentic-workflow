using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the review threads (#2980).</summary>
internal static partial class Labels
{
    internal const string ReviewThreadOnPull = "Pull request";

    internal const string ReviewThreadOldLine = " (removed line)";

    internal const string ReviewThreadShow = "Show";

    internal const string ReviewThreadHide = "Hide";

    internal static string ReviewThreadState(bool resolved, bool outdated) => (resolved, outdated) switch
    {
        (true, true) => "Resolved · Outdated",
        (true, false) => "Resolved",
        (false, true) => "Outdated",
        _ => string.Empty,
    };

    internal static string ReviewThreadsNote(int count) => count switch
    {
        0 => string.Empty,
        1 => "1 thread",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} threads"),
    };

    internal static string ReviewThreadSummary(string author, int comments) =>
        string.Create(CultureInfo.InvariantCulture, $"{author} · {comments} {(comments == 1 ? "comment" : "comments")}");

    internal static string ReviewThreadWhen(DateTimeOffset at) => at.ToString("d MMM HH:mm", CultureInfo.InvariantCulture);

    internal static string ReviewThreadName(string where, string state, string summary) =>
        string.Join(", ", new[] { "Review thread on " + where, state, summary }.Where(static p => p.Length > 0));
}
