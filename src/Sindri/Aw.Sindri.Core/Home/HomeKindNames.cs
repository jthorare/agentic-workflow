namespace Aw.Sindri.Core.Home;

/// <summary>The name of each <see cref="HomeKind"/> on the wire and in the profile ('home.rank.weights.&lt;reason&gt;'): the member's JsonStringEnumMemberName.</summary>
public static class HomeKindNames
{
    /// <summary>The name of one kind.</summary>
    /// <param name="kind">The row kind.</param>
    /// <returns>The name, such as 'review-requested'.</returns>
    public static string Of(HomeKind kind) => string.Empty;

    /// <summary>The kind a name stands for.</summary>
    /// <param name="name">The name, compared as written.</param>
    /// <param name="kind">The kind when the name is known.</param>
    /// <returns>True when some kind has this name.</returns>
    public static bool TryParse(string name, out HomeKind kind)
    {
        _ = name;
        kind = default;
        return false;
    }
}
