using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Sindri.Core.PublicText;

namespace Aw.Sindri.Features.PublicCheck;

/// <summary>A diff's lines without its context lines: only what it adds or removes, and what stands outside its hunks.</summary>
internal static partial class DiffLines
{
    internal static IEnumerable<PublicLine> Of(string name, string text)
    {
        var (old, added, number) = (0, 0, 0);
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var line = raw.TrimEnd('\r');
            if (old > 0 || added > 0)
            {
                var sign = line.Length > 0 ? line[0] : ' ';
                old -= sign is ' ' or '-' ? 1 : 0;
                added -= sign is ' ' or '+' ? 1 : 0;
                if (sign is '+' or '-')
                {
                    yield return new PublicLine(sign == '-' ? name + " (removed line)" : name, number, line[1..], PublicTextKind.Other);
                }
            }
            else if (HunkPattern.Match(line) is { Success: true } hunk)
            {
                // why: the text after the second '@@' is a line of context
                (old, added) = (Count(hunk.Groups["old"]), Count(hunk.Groups["added"]));
            }
            else
            {
                yield return new PublicLine(name, number, line, PublicTextKind.Other);
            }
        }
    }

    private static int Count(Group group) => group.Success ? int.Parse(group.Value, CultureInfo.InvariantCulture) : 1;

    [GeneratedRegex(@"\A@@ -[0-9]+(?:,(?<old>[0-9]{1,9}))? \+[0-9]+(?:,(?<added>[0-9]{1,9}))? @@", RegexOptions.ExplicitCapture, 1000)]
    private static partial Regex HunkPattern { get; }
}
