namespace Aw.Evidence.Core.Ios;

/// <summary>Reads a flag that lists names of a small fixed set, as --poses and --looks do.</summary>
internal static class NamedList
{
    /// <summary>The named values in the set's own order; the whole set when <paramref name="text"/> is null, and null when a name is unknown or none is given.</summary>
    internal static IReadOnlyList<T>? Parse<T>(string? text, IReadOnlyList<T> all, Func<T, string> nameOf)
    {
        if (text is null)
        {
            return all;
        }

        var names = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return names.Length > 0 && names.All(n => all.Any(v => string.Equals(nameOf(v), n, StringComparison.Ordinal)))
            ? [.. all.Where(v => names.Contains(nameOf(v), StringComparer.Ordinal))]
            : null;
    }
}
