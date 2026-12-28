using System.Globalization;
using System.Text;

namespace Aw.Sindri.Features.Boards;

/// <summary>What a board's icon may hold (issue 6105).</summary>
internal static class BoardIconText
{
    /// <summary>The most text elements an icon has: a family emoji is one.</summary>
    internal const int MaxElements = 4;

    private const int MaxLength = 64;
    private const int Joiner = 0x200D;
    private const string BlackFlag = "\U0001F3F4";

    /// <summary>True when <paramref name="icon"/> is short, has something to see and holds no invisible or direction-changing character.</summary>
    internal static bool IsUsable(string icon) =>
        icon.Length is > 0 and <= MaxLength
        && new StringInfo(icon).LengthInTextElements <= MaxElements
        && icon.EnumerateRunes().Any(Draws)
        && Elements(icon).All(IsClean);

    private static IEnumerable<string> Elements(string text)
    {
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            yield return elements.GetTextElement();
        }
    }

    // the joiner builds an emoji, and tag characters spell a flag (England's) after the black flag; every other format character hides or reorders text
    private static bool IsClean(string element)
    {
        var flag = element.StartsWith(BlackFlag, StringComparison.Ordinal);
        return element.EnumerateRunes().All(r => r.Value == Joiner || (flag && IsTag(r)) || !IsHidden(r));
    }

    private static bool IsTag(Rune rune) => rune.Value is >= 0xE0020 and <= 0xE007F;

    private static bool IsHidden(Rune rune) =>
        Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    private static bool Draws(Rune rune) => !IsHidden(rune) && !Rune.IsWhiteSpace(rune) && Rune.GetUnicodeCategory(rune) != UnicodeCategory.NonSpacingMark;
}
