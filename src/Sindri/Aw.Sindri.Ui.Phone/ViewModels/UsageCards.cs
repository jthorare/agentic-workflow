using System.Globalization;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Turns what Sindri answered into one card per provider, with every time in the phone's own zone.</summary>
internal static class UsageCards
{
    private const string NotKnown = "Sindri doesn't know how much is left.";
    private static readonly TimeSpan _old = TimeSpan.FromMinutes(30);

    internal static IReadOnlyList<UsageCard> From(UsageLimitsView limits, PhoneTime time) =>
        [Card("Codex", "codex", limits, time), Card("Claude", "claude-code", limits, time)];

    private static UsageCard Card(string name, string provider, UsageLimitsView limits, PhoneTime time)
    {
        var found = limits.Providers.FirstOrDefault(p => string.Equals(p.Provider, provider, StringComparison.Ordinal));
        if (found is null || !string.Equals(found.State, "ok", StringComparison.Ordinal))
        {
            return new(name, NotKnown, AsOf: null, IsOld: false, []);
        }

        var now = time.Now;
        var old = found.ObservedAt is not { } at || now - at > _old;
        return new(name, Unknown: null, found.ObservedAt is { } seen ? "as of " + time.Past(seen) : "time not known", old, [.. found.Windows.Select(w => Bar(w, time))]);
    }

    /// <summary>
    /// What holds a session of <paramref name="provider"/> that stopped at <paramref name="since"/>: a window that is full. With none full, a figure read after the stop says that usage is left
    /// again; an older one names a window that has started over since, else the fullest. With its age when the figure is old; null when Sindri has no window of it.
    /// </summary>
    internal static string? Holding(string provider, UsageLimitsView limits, PhoneTime time, DateTimeOffset since)
    {
        var card = Card(provider, provider, limits, time);
        var fullest = card.Bars.Where(static b => b.Used is not null).MaxBy(static b => b.Used);
        var found = limits.Providers.FirstOrDefault(p => string.Equals(p.Provider, provider, StringComparison.Ordinal));
        string? words;
        // why: the card writes the share with no decimals, so from 99.5 it reads "100% used"
        if (fullest is { Used: >= 99.5 })
        {
            words = Named(fullest);
        }
        else if (card.Bars.Count > 0 && found?.ObservedAt > since)
        {
            words = "There is usage left again";
        }
        else
        {
            var bar = StartedOver(card, found, time.Now, since) ?? fullest;
            words = bar is null ? null : Named(bar);
        }

        return words is null || !card.IsOld ? words : words + " (" + card.AsOf + ")";
    }

    private static string Named(UsageBar bar) => bar.Label + ": " + bar.Text;

    // why: the card holds one bar per window, in the windows' order
    private static UsageBar? StartedOver(UsageCard card, UsageProviderView? found, DateTimeOffset now, DateTimeOffset since) =>
        card.Bars.Zip(found?.Windows ?? [])
            .Where(p => p.Second.ResetsAt is { } at && at <= now && at > since)
            .OrderBy(static p => p.Second.ResetsAt)
            .Select(static p => p.First)
            .FirstOrDefault();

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
