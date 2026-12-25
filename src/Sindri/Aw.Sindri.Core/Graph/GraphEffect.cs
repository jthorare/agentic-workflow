namespace Aw.Sindri.Core.Graph;

/// <summary>The words of a node's 'effect' (teams seam 5): what a second run of a step would change outside.</summary>
public static class GraphEffect
{
    /// <summary>Changes nothing outside: it runs again by itself.</summary>
    public const string Read = "read";

    /// <summary>The target takes a key, so a second call does nothing: it runs again with the same key.</summary>
    public const string Keyed = "keyed";

    /// <summary>The block can look whether it already happened: it looks first.</summary>
    public const string Checked = "checked";

    /// <summary>Nobody can tell: the owner is asked.</summary>
    public const string Once = "once";

    /// <summary>Whether <paramref name="value"/> is one of the four words.</summary>
    /// <param name="value">The word.</param>
    /// <returns>True for a known word.</returns>
    public static bool IsKnown(string value) =>
        string.Equals(value, Read, StringComparison.Ordinal) || string.Equals(value, Keyed, StringComparison.Ordinal) || string.Equals(value, Checked, StringComparison.Ordinal) || string.Equals(value, Once, StringComparison.Ordinal);
}
