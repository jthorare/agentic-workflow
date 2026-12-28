using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Testing;

/// <summary>Applies a collector's plan to a set of Home rows the way the Home projection folds the plan's events: raise, reopen, wake, change, done, clear.</summary>
public static class HomePlanFold
{
    /// <summary>The rows after <paramref name="plan"/>.</summary>
    /// <param name="held">The rows before.</param>
    /// <param name="plan">The plan.</param>
    /// <returns>The rows after, in id order.</returns>
    public static IReadOnlyList<HomeRow> Apply(IReadOnlyList<HomeRow> held, HomePlan plan)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(plan);
        var rows = held.ToDictionary(static r => r.Id.Value, StringComparer.Ordinal);
        foreach (var raise in plan.Raised)
        {
            rows[raise.Row.Id.Value] = raise.Row;
        }

        foreach (var open in plan.Reopened.Where(o => rows.ContainsKey(o.Id.Value)))
        {
            rows[open.Id.Value] = rows[open.Id.Value] with { Version = open.Version, State = HomeState.Open, DoneAt = null };
        }

        foreach (var awake in plan.Woke.Where(w => rows.ContainsKey(w.Id.Value)))
        {
            rows[awake.Id.Value] = rows[awake.Id.Value] with { Version = awake.Version, State = HomeState.Open, SnoozeUntil = null };
        }

        foreach (var change in plan.Changed.Where(c => rows.ContainsKey(c.Row.Id.Value)))
        {
            rows[change.Row.Id.Value] = Change(rows[change.Row.Id.Value], change);
        }

        foreach (var done in plan.Settled.Where(d => rows.ContainsKey(d.Id.Value)))
        {
            rows[done.Id.Value] = rows[done.Id.Value] with { Version = done.Version, State = HomeState.Done, DoneAt = done.At };
        }

        foreach (var id in plan.Cleared)
        {
            _ = rows.Remove(id.Value);
        }

        return [.. rows.Values.OrderBy(static r => r.Id.Value, StringComparer.Ordinal)];
    }

    private static HomeRow Change(HomeRow row, HomeRaise raise) => row with
    {
        Version = raise.Row.Version,
        Title = raise.Row.Title,
        Facts = raise.Row.Facts,
        WaitsOn = raise.Row.WaitsOn,
        Links = raise.Row.Links,
        Actions = raise.Row.Actions,
        Source = raise.Row.Source,
        Decision = raise.Row.Decision ?? row.Decision,
        Repo = row.Repo ?? raise.Row.Repo,
        Since = raise.Restarted ? raise.Row.Since : row.Since,
    };
}
