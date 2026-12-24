using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Aw.Shared;

/// <summary>
/// Refuses a YAML text before its tree is built. Linked into three projects, each of which has YamlDotNet already:
/// Aw.Context.Infrastructure (map and review files), Aw.Judge.Infrastructure (trait files) and
/// Aw.Sindri.Infrastructure (workflows, profiles and skill manifests).
/// </summary>
internal static class YamlGuard
{
    /// <summary>The most containers that may be open inside each other.</summary>
    internal const int MaxDepth = 32;

    /// <summary>What a too deep file is refused with.</summary>
    internal const string TooDeep = "nesting is too deep";

    // why: read as a flat run of events first. Building the tree recurses once per level and hashes each key with all its aliases expanded, so deep nesting crashed and a few hundred bytes of aliases ran for seconds.
    /// <summary>The first anchor, alias, tag or too deep container, with its line and column; null when there is none.</summary>
    /// <param name="yaml">The YAML text.</param>
    /// <param name="notPlain">What an anchor, alias or tag is refused with.</param>
    /// <param name="maxOpen">The most containers that may be open inside each other.</param>
    /// <returns>Null when the tree may be built, otherwise the problem.</returns>
    /// <exception cref="YamlException">The text isn't YAML.</exception>
    internal static string? Refused(string yaml, string notPlain, int maxOpen = MaxDepth)
    {
        var parser = new Parser(new StringReader(yaml));
        var open = 0;
        while (parser.MoveNext())
        {
            var read = parser.Current;
            if (read is AnchorAlias or NodeEvent { Anchor.IsEmpty: false } or NodeEvent { Tag.IsEmpty: false })
            {
                return At(read.Start, notPlain);
            }

            if (read is MappingStart or SequenceStart && ++open > maxOpen)
            {
                return At(read.Start, TooDeep);
            }

            if (read is MappingEnd or SequenceEnd)
            {
                open--;
            }
        }

        return null;
    }

    /// <summary>The problem, led by its line and column.</summary>
    /// <param name="mark">Where it is.</param>
    /// <param name="problem">What it is.</param>
    /// <returns>One line.</returns>
    internal static string At(Mark mark, string problem) => string.Create(CultureInfo.InvariantCulture, $"line {mark.Line}, column {mark.Column}: {problem}");
}
