using System.Globalization;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Turns what Sindri answered into one card per provider, with every time in the phone's own zone.</summary>
internal static class UsageCards
{
    private const string NotKnown = "Sindri doesn't know how much is left.";
    private static readonly TimeSpan _old = TimeSpan.FromMinutes(30);

    internal static IReadOnlyList<UsageCard> From(UsageLimitsView limits, TimeProvider clock) =>
        [Card("Codex", "codex", limits, clock), Card("Claude", "claude-code", limits, clock)];

    private static UsageCard Card(string name, string provider, UsageLimitsView limits, TimeProvider clock)
    {
        var found = limits.Providers.FirstOrDefault(p => string.Equals(p.Provider, provider, StringComparison.Ordinal));
        if (found is null || !string.Equals(found.State, "ok", StringComparison.Ordinal))
        {
            return new(name, NotKnown, AsOf: null, IsOld: false, []);
        }

        var time = PhoneTime.Of(clock);
        var old = found.ObservedAt is not { } at || time.Now - at > _old;
        return new(name, Unknown: null, found.ObservedAt is { } seen ? "as of " + time.Past(seen) : "time not known", old, [.. found.Windows.Select(w => Bar(w, time))]);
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
            return new(name, Used: null, NotKnown);
        }

        var share = string.Create(CultureInfo.InvariantCulture, $"{used:0}% used, ");
        var resets = window.ResetsAt is { } at ? "resets " + time.Coming(at) : "reset time not known";
        return new(name, used, share + resets);
    }
}
