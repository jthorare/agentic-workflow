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
        Strictness(value) >= 0;

    /// <summary>Whether a step that says <paramref name="value"/> is at least as strict as a block that says <paramref name="block"/>: read, keyed, checked, once, from least to most strict.</summary>
    /// <param name="value">The step's word.</param>
    /// <param name="block">The block's word.</param>
    /// <returns>True when the step is not weaker than the block.</returns>
    public static bool IsAtLeast(string value, string block) => Strictness(value) >= Strictness(block);

    private static int Strictness(string value) => value switch
    {
        Read => 0,
        Keyed => 1,
        Checked => 2,
        Once => 3,
        _ => -1,
    };
}
