using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the filters, the decision rows and the source line of Home as rows (issue 5250).</summary>
internal static partial class Labels
{
    /// <summary>What a screen reader says for the filters as a whole.</summary>
    internal const string HomeFiltersName = "Home filters";

    /// <summary>The first choice of the project filter.</summary>
    internal const string HomeAllProjects = "All projects";

    /// <summary>The first choice of the urgency filter.</summary>
    internal const string HomeAnyUrgency = "Any urgency";

    /// <summary>The empty list while a source could not be read: it never says that nothing needs the owner (home spec §5.5).</summary>
    internal const string HomeNothingRead = "Nothing waiting in what Sindri could read";

    /// <summary>An urgency as the filter names it.</summary>
    /// <param name="urgency">'blocking', 'waiting' or 'later'.</param>
    /// <returns>The words.</returns>
    internal static string HomeUrgency(string urgency) => urgency switch
    {
        "blocking" => "Blocking",
        "waiting" => "Waiting",
        "later" => "Can wait",
        _ => "Other",
    };

    /// <summary>How many of the tab's rows the filters let through.</summary>
    /// <param name="shown">The rows that show.</param>
    /// <param name="all">The tab's rows.</param>
    /// <returns>"2 of 6 shown".</returns>
    internal static string HomeShownOf(int shown, int all) => string.Create(CultureInfo.InvariantCulture, $"{shown} of {all} shown");

    /// <summary>The one line of a tab whose rows the filters all hide.</summary>
    /// <param name="hidden">The rows hidden.</param>
    /// <returns>The line.</returns>
    internal static string HomeNoMatch(int hidden) =>
        hidden == 1 ? "No match: the filters hide 1 row" : string.Create(CultureInfo.InvariantCulture, $"No match: the filters hide {hidden} rows");

    /// <summary>The why cell of a decision that more than one place asks for.</summary>
    /// <param name="places">How many places.</param>
    /// <returns>"3 places ask".</returns>
    internal static string HomePlacesAsk(int places) => string.Create(CultureInfo.InvariantCulture, $"{places} places ask");

    /// <summary>A source of Home rows in plain words; one this app does not know is "another source", never its raw name.</summary>
    /// <param name="name">The source's name.</param>
    /// <returns>The words.</returns>
    internal static string HomeSource(string name) => name switch
    {
        "workflow-questions" => "workflow questions",
        "aw-meta-owner" => "questions from agent lanes",
        "home-lanes" => "agent lanes",
        "home-runs" => "failed runs",
        "reviews" => "reviews",
        "boards" => "boards",
        "skill-sessions" => "waiting skills",
        _ => "another source",
    };

    /// <summary>One source in the source line: its words and when it was last read whole.</summary>
    /// <param name="name">The source's name.</param>
    /// <param name="at">The last good read, or null for none since Sindri started.</param>
    /// <param name="now">The time now, in the owner's time zone; a read on another day names the day.</param>
    /// <param name="zone">The owner's time zone for DST-accurate conversion; null falls back to <paramref name="now"/>'s offset.</param>
    /// <returns>"workflow questions (last read 14:02)".</returns>
    internal static string HomeSourceRead(string name, DateTimeOffset? at, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (at is not { } read)
        {
            return HomeSource(name) + " (not read yet)";
        }

        var local = zone is null ? read.ToOffset(now.Offset) : TimeZoneInfo.ConvertTime(read, zone);
        var localNow = zone is null ? now : TimeZoneInfo.ConvertTime(now, zone);
        return $"{HomeSource(name)} (last read {local.ToString(local.Date == localNow.Date ? "HH:mm" : "d MMM HH:mm", CultureInfo.InvariantCulture)})";
    }

    /// <summary>The sources that could not be read for one reason.</summary>
    /// <param name="sources">The sources, as <see cref="HomeSourceRead"/> or <see cref="HomeSource"/> writes them.</param>
    /// <param name="reason">Why, on one line, or empty when Sindri gives no reason.</param>
    /// <returns>"reviews (last read 08:52): your GitHub login is not set".</returns>
    internal static string HomeSourcesFor(IEnumerable<string> sources, string reason)
    {
        var names = string.Join(", ", sources);
        return reason.Length == 0 ? names : $"{names}: {reason}";
    }

    /// <summary>The quiet line over the list that names the sources Sindri could not read in time. Two or more entries go on a line each, so no reason's text can look like the next source.</summary>
    /// <param name="entries">The sources, as <see cref="HomeSourcesFor"/> writes them.</param>
    /// <returns>The line.</returns>
    internal static string HomeSourcesBehind(IReadOnlyList<string> entries) =>
        entries.Count == 1 ? "Not up to date: " + entries[0] : "Not up to date:\n" + string.Join('\n', entries);
}
