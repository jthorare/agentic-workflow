using System.Globalization;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Projects.Cards;

/// <summary>
/// Builds the Projects page's freshness rows (#2806): one row per user-facing source (merging Linear's project and issue feeds into 'linear'),
/// plain product words in Text with the failure code kept apart in Code, and Reconnect set when signing in or connecting fixes the failure.
/// </summary>
internal static class ProjectFreshness
{
    private static readonly HashSet<string> _reconnectCodes = new(StringComparer.Ordinal)
    {
        "SND-CONTEXT-002",
        "SND-CONTEXT-071",
        "AW-CONNECTORS-002",
        "AW-CONNECTORS-007",
    };

    /// <summary>Builds the page's freshness rows in source order, appending a Context failure row when Context could not answer.</summary>
    /// <param name="inputs">The page's inputs.</param>
    /// <param name="now">The clock's now, for "synced N min ago".</param>
    /// <returns>One row per user-facing source.</returns>
    internal static List<ProjectFreshnessRow> Rows(ProjectPageInputs inputs, DateTimeOffset now)
    {
        var rows = new List<ProjectFreshnessRow>();
        if (inputs.Freshness.IsSuccess)
        {
            foreach (var group in inputs.Freshness.Value.GroupBy(static s => UserSource(s.Source), StringComparer.Ordinal).OrderBy(static g => OrderOf(g.Key)))
            {
                rows.Add(Merge(group.Key, group, now));
            }
        }

        if (inputs.Facts.IsError || inputs.Freshness.IsError)
        {
            var error = inputs.Facts.IsError ? inputs.Facts.Error : inputs.Freshness.Error;
            rows.Add(new ProjectFreshnessRow("context", ProjectFreshnessState.Failing, OneLine(error.Message), At: null) { Code = error.Code });
        }

        return rows;
    }

    /// <summary>The first trimmed line of a failure message.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The first line, trimmed.</returns>
    internal static string OneLine(string message) => message.Split('\n', 2)[0].Trim();

    private static ProjectFreshnessRow Merge(string source, IEnumerable<ProjectSourceFreshness> entries, DateTimeOffset now)
    {
        List<ProjectSourceFreshness> list = [.. entries.OrderBy(static s => FeedOrder(s.Source))];
        if (PickFailure(list) is { } failure)
        {
            return new ProjectFreshnessRow(source, ProjectFreshnessState.Failing, FailureText(failure.Code), failure.At) { Code = failure.Code, Reconnect = IsReconnect(failure.Code) };
        }

        var synced = LatestSync(list);
        return list.Exists(static s => !s.Usable)
            ? new ProjectFreshnessRow(source, ProjectFreshnessState.Syncing, "still syncing", synced)
            : new ProjectFreshnessRow(source, ProjectFreshnessState.Ok, SyncedText(synced, now), synced);
    }

    private static (string Code, DateTimeOffset? At)? PickFailure(List<ProjectSourceFreshness> list)
    {
        (string Code, DateTimeOffset? At)? first = null;
        foreach (var item in list)
        {
            if (item.LastCode is not { } code)
            {
                continue;
            }

            if (IsReconnect(code))
            {
                return (code, item.LastSync);
            }

            first ??= (code, item.LastSync);
        }

        return first;
    }

    private static string UserSource(string source) =>
        string.Equals(source, "linear-projects", StringComparison.Ordinal) ? "linear" : source;

    private static int OrderOf(string source) =>
        string.Equals(source, "linear", StringComparison.Ordinal) ? 0
        : string.Equals(source, "github", StringComparison.Ordinal) ? 1
        : 2;

    private static int FeedOrder(string source) => string.Equals(source, "linear-projects", StringComparison.Ordinal) ? 0 : 1;

    private static bool IsReconnect(string code) => _reconnectCodes.Contains(code);

    private static string FailureText(string code) =>
        string.Equals(code, "SND-CONTEXT-002", StringComparison.Ordinal) ? "isn't connected"
        : IsReconnect(code) ? "needs sign-in"
        : "sync failed";

    private static DateTimeOffset? LatestSync(List<ProjectSourceFreshness> list) =>
        list.Where(static s => s.LastSync.HasValue).Select(static s => s.LastSync).DefaultIfEmpty().Max();

    private static string SyncedText(DateTimeOffset? at, DateTimeOffset now)
    {
        if (at is null)
        {
            return "synced";
        }

        var minutes = (long)Math.Floor((now - at.Value).TotalMinutes);
        return minutes switch
        {
            < 1 => "synced just now",
            < 60 => string.Create(CultureInfo.InvariantCulture, $"synced {minutes} min ago"),
            _ => string.Create(CultureInfo.InvariantCulture, $"synced {minutes / 60} h ago"),
        };
    }
}
