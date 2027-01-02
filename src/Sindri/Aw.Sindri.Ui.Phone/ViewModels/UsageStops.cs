using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Sindri.Contracts.Home;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Turns Home's rows about agents out of usage into rows that open the agent, with every time in the phone's own zone.</summary>
internal static partial class UsageStops
{
    private const string Id = "lane:limited:";

    /// <summary>One row.</summary>
    /// <param name="row">Home's row.</param>
    /// <param name="sessions">The live sessions, or null when they weren't read.</param>
    /// <param name="time">How the phone says a time.</param>
    /// <param name="open">Opens a session, under a title.</param>
    /// <param name="wall">Opens the Wall.</param>
    /// <returns>The row.</returns>
    internal static UsageStop From(HomeRowView row, SessionList? sessions, PhoneTime time, Action<string, WallTarget> open, Action wall)
    {
        var agent = row.Id.StartsWith(Id, StringComparison.Ordinal) ? row.Id[Id.Length..] : null;
        var session = agent is null ? null : SessionOf(agent, sessions);
        var said = Local(row.Title, time);
        var (name, line) = agent is not null && said.StartsWith(agent + ": ", StringComparison.Ordinal) && said.Length > agent.Length + 2
            ? (agent, char.ToUpperInvariant(said[agent.Length + 2]) + said[(agent.Length + 3)..])
            : (said, null);
        return new(name, line, session, new PhoneCommand(session is null ? wall : () => open(name, session)));
    }

    /// <summary>Sindri's words with each "resets Dec 23 17:00 UTC" said in the phone's zone.</summary>
    /// <param name="words">The words.</param>
    /// <param name="time">How the phone says a time.</param>
    /// <returns>The words.</returns>
    internal static string Local(string words, PhoneTime time) => Utc.Replace(words, found =>
    {
        if (Nearest(found.Groups["at"].Value, time.Now) is not { } at)
        {
            return found.Value;
        }

        var resets = found.Groups["resets"].Success;
        var (word, said) = at > time.Now ? ("resets ", time.Coming(at)) : ("reset ", time.Past(at));
        return (resets ? word : string.Empty) + said.Replace(' ', '\u00a0');   // why: the day stays with its time where the line wraps
    });

    // why: two teams can each have a lane of that name, and a tap must never open another team's agent
    private static WallTarget? SessionOf(string agent, SessionList? sessions) =>
        sessions?.Sessions.Where(s => string.Equals(s.Lane?.Lane, agent, StringComparison.Ordinal)).Take(2).ToList() is [var only]
            ? new(only.Provider, only.Id)
            : null;

    // why: Sindri leaves the year out, and a limit resets within days, so the year that brings the time nearest to now is the right one
    private static DateTimeOffset? Nearest(string at, DateTimeOffset now)
    {
        DateTimeOffset? nearest = null;
        for (var year = now.Year - 1; year <= now.Year + 1; year++)
        {
            var dated = string.Create(CultureInfo.InvariantCulture, $"{year} {at}");
            if (DateTimeOffset.TryParseExact(dated, "yyyy MMM d HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var read)
                && (nearest is not { } before || (read - now).Duration() < (before - now).Duration()))
            {
                nearest = read;
            }
        }

        return nearest;
    }

    [GeneratedRegex(@"(?<resets>resets )?(?<at>[A-Z][a-z]{2} \d{1,2} \d{2}:\d{2}) UTC",
        RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Utc { get; }
}
