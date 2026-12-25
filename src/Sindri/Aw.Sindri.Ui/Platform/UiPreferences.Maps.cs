namespace Aw.Sindri.Ui.Platform;

/// <summary>The maps kept in <see cref="UiPreferences"/>: newest last, and compared by their entries.</summary>
internal sealed partial record UiPreferences
{
    /// <summary>The map with <paramref name="key"/> set to <paramref name="value"/> and listed last (the newest), or gone when the value is null.</summary>
    internal static Dictionary<string, T> WithNewest<T>(IReadOnlyDictionary<string, T>? all, string key, T? value)
        where T : class
    {
        // why: a rebuilt dictionary lists its entries in the order added; Remove then add would reuse the old slot
        var next = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var (k, v) in all ?? new Dictionary<string, T>(StringComparer.Ordinal))
        {
            if (!string.Equals(k, key, StringComparison.Ordinal))
            {
                next[k] = v;
            }
        }

        if (value is not null)
        {
            next[key] = value;
        }

        return next;
    }

    private static bool SameMap<T>(IReadOnlyDictionary<string, T>? a, IReadOnlyDictionary<string, T>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? new Dictionary<string, T>(StringComparer.Ordinal)).All(e => b is not null && b.TryGetValue(e.Key, out var v) && EqualityComparer<T>.Default.Equals(e.Value, v));

    private static bool SameViewed(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? a, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)).All(e => b is not null && b.TryGetValue(e.Key, out var files) && SameMap(e.Value, files));
}
