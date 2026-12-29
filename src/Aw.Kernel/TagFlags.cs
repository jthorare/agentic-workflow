namespace Aw.Kernel;

/// <summary>
/// The only flags spelled with tag characters that exist: England, Scotland and Wales. A tag character is invisible, so anywhere else it is hidden text (issue 6105).
/// </summary>
public static class TagFlags
{
    private static readonly string[] _all = [Spell("gbeng"), Spell("gbsct"), Spell("gbwls")];

    /// <summary>True when <paramref name="element"/> is exactly one of the three flags.</summary>
    /// <param name="element">One text element.</param>
    /// <returns>True for one of the three flags.</returns>
    public static bool Holds(string element) => _all.Contains(element, StringComparer.Ordinal);

    // the black flag, a tag letter for each letter of the region, and the closing tag
    private static string Spell(string region) =>
        "\U0001F3F4" + string.Concat(region.Select(static letter => char.ConvertFromUtf32(0xE0000 + letter))) + "\U000E007F";
}
