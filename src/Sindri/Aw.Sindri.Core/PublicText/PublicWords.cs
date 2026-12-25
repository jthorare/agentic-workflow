using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.PublicText;

/// <summary>Splits text into lower-case words without accents: at what is no letter or digit, at a camel-case hump and between letters and digits.</summary>
internal static partial class PublicWords
{
    internal static IReadOnlyList<string> Of(string text) =>
        [.. WordPattern.Matches(Plain(text)).Select(static m => m.Value.ToLowerInvariant())];

    private static string Plain(string text)
    {
        var plain = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                _ = plain.Append(c);
            }
        }

        return plain.ToString();
    }

    [GeneratedRegex(@"\p{Lu}+(?!\p{Ll})|\p{Lu}?\p{Ll}+|\p{Lo}+|\p{Nd}+", RegexOptions.None, 5000)]
    private static partial Regex WordPattern { get; }
}
