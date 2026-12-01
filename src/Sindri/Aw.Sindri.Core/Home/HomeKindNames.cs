using System.Reflection;
using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Home;

/// <summary>The name of each <see cref="HomeKind"/> on the wire and in the profile ('home.rank.weights.&lt;reason&gt;'): the member's JsonStringEnumMemberName.</summary>
public static class HomeKindNames
{
    private static readonly IReadOnlyDictionary<HomeKind, string> _names = Enum.GetValues<HomeKind>().ToDictionary(static k => k, static k => NameOf(k));

    private static readonly IReadOnlyDictionary<string, HomeKind> _kinds = _names.ToDictionary(static p => p.Value, static p => p.Key, StringComparer.Ordinal);

    /// <summary>Every name, in the order of the kinds.</summary>
    public static IReadOnlyList<string> All { get; } = [.. _names.OrderBy(static p => p.Key).Select(static p => p.Value)];

    /// <summary>The name of one kind.</summary>
    /// <param name="kind">The row kind.</param>
    /// <returns>The name, such as 'review-requested'.</returns>
    public static string Of(HomeKind kind) => _names[kind];

    /// <summary>The kind a name stands for.</summary>
    /// <param name="name">The name, compared as written.</param>
    /// <param name="kind">The kind when the name is known.</param>
    /// <returns>True when some kind has this name.</returns>
    public static bool TryParse(string name, out HomeKind kind)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _kinds.TryGetValue(name, out kind);
    }

    private static string NameOf(HomeKind kind) =>
        typeof(HomeKind).GetField(kind.ToString())?.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? kind.ToString();
}
