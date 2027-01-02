using System.Globalization;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Turns what Sindri answered into one card per provider, with every time in the phone's own zone.</summary>
internal static class UsageCards
{
    private static readonly TimeSpan _old = TimeSpan.FromMinutes(30);

    internal static IReadOnlyList<UsageCard> From(UsageLimitsView limits, SessionList? sessions, TimeProvider clock) =>
        [Card("Codex", "codex", limits, sessions, clock), Card("Claude", "claude-code", limits, sessions, clock)];

    private static UsageCard Card(string name, string provider, UsageLimitsView limits, SessionList? sessions, TimeProvider clock)
    {
        var found = limits.Providers.FirstOrDefault(p => string.Equals(p.Provider, provider, StringComparison.Ordinal));
        if (found is null || !string.Equals(found.State, "ok", StringComparison.Ordinal))
        {
            var live = sessions?.Sessions.Where(s => string.Equals(s.Provider, provider, StringComparison.Ordinal)).ToList();
            return new(name, $"No limit figure for {name} yet.", AsOf: null, IsOld: false, [], live is null ? null : Live(name, live));
        }

        var time = PhoneTime.Of(clock);
        var old = found.ObservedAt is not { } at || time.Now - at > _old;
        return new(name, Unknown: null, found.ObservedAt is { } seen ? "as of " + time.Past(seen) : "time not known", old, [.. found.Windows.Select(w => Bar(w, time))]);
    }

    private static string Live(string name, IReadOnlyList<SessionRowView> sessions)
    {
        if (sessions.Count == 0)
        {
            return $"No {name} sessions running.";
        }

        (string State, string Words)[] states = [("running", "running"), ("asking", "waiting on you"), ("idle", "idle")];
        var parts = states.Select(s => (Count: sessions.Count(r => string.Equals(r.State, s.State, StringComparison.Ordinal)), s.Words))
            .Where(static p => p.Count > 0)
            .Select(static p => string.Create(CultureInfo.InvariantCulture, $"{p.Count} {p.Words}"))
            .ToList();
        var all = string.Create(CultureInfo.InvariantCulture, $"{sessions.Count} live {(sessions.Count == 1 ? "session" : "sessions")}");
        return parts.Count == 0 ? all : all + ": " + string.Join(", ", parts);
    }

    // why: a share read before the window started over says nothing about the new one, so there is no bar
    private static UsageBar Bar(UsageWindowView window, PhoneTime time)
    {
        var name = window.Name switch
        {
            "5h" => "5 hours",
            "weekly" => "Week",
            _ => window.Name,
        };
        if (window.ResetsAt is { } passed && passed <= time.Now)
        {
            return new(name, Used: null, time.Passed(passed));
        }

        if (window.UsedPct is not { } used)
        {
            return new(name, Used: null, "No figure yet.");
        }

        return new(name, Math.Round(used, MidpointRounding.AwayFromZero), window.ResetsAt is { } at ? "Resets " + time.Coming(at) : "Reset time not known");
    }
}
