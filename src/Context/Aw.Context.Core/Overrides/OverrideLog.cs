namespace Aw.Context.Core.Overrides;

/// <summary>The override history read as a log (S-4): oldest first, with the undone rows and the undo rows themselves set aside.</summary>
public static class OverrideLog
{
    /// <summary>The overrides in application order: by time, then by id.</summary>
    /// <param name="overrides">Every override.</param>
    /// <returns>The same rows, ordered.</returns>
    public static IReadOnlyList<MapOverride> Ordered(IReadOnlyList<MapOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        return [.. Indexed(overrides).Select(x => x.Row)];
    }

    /// <summary>The ids of the overrides an effective undo reverses. An undo that is itself undone reverses nothing, so the row it named counts again.</summary>
    /// <param name="overrides">Every override.</param>
    /// <returns>The reversed ids.</returns>
    public static IReadOnlySet<string> Undone(IReadOnlyList<MapOverride> overrides) => ReversedIds(Indexed(overrides));

    /// <summary>The overrides that still act: not reversed, and not undo rows.</summary>
    /// <param name="overrides">Every override.</param>
    /// <returns>The rows, in application order.</returns>
    public static IReadOnlyList<MapOverride> Active(IReadOnlyList<MapOverride> overrides)
    {
        var ordered = Indexed(overrides);
        var undone = ReversedIds(ordered);
        return [.. ordered.Where(x => x.Row.Action != OverrideAction.Undo && !undone.Contains(x.Id)).Select(x => x.Row)];
    }

    // Hash once per row. Reuse the same order and ids for the reverse undo pass and the forward application pass.
    private static (MapOverride Row, string Id)[] Indexed(IReadOnlyList<MapOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        return [.. overrides.Select(o => (Row: o, Id: o.ToId().Value)).OrderBy(x => x.Row.At).ThenBy(x => x.Id, StringComparer.Ordinal)];
    }

    private static HashSet<string> ReversedIds((MapOverride Row, string Id)[] ordered)
    {
        var undone = new HashSet<string>(StringComparer.Ordinal);
        for (var i = ordered.Length - 1; i >= 0; i--)
        {
            var (row, id) = ordered[i];
            if (row is { Action: OverrideAction.Undo, Undoes: { } target } && !undone.Contains(id))
            {
                _ = undone.Add(target.Value);
            }
        }

        return undone;
    }

    /// <summary>Whether an override decides a proposal: an accept, a reject, a merge or a delete. A rename or a move doesn't.</summary>
    /// <param name="o">The override.</param>
    /// <returns>True when it decides.</returns>
    public static bool Decides(MapOverride o)
    {
        ArgumentNullException.ThrowIfNull(o);
        return o.Action is OverrideAction.Accept or OverrideAction.Reject or OverrideAction.Merge or OverrideAction.Delete;
    }
}
