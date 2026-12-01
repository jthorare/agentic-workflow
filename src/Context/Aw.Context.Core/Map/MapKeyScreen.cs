using Aw.Context.Core.Engine;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Core.Map;

/// <summary>
/// The scrub check of a map file's keys (#4840). A key is stored raw and every answer sends it raw, so a key the scrubber
/// would redact or block never enters the map: import and its preview refuse the file (SND-CONTEXT-262), naming the key
/// path and the rule, never the key text.
/// </summary>
internal static class MapKeyScreen
{
    /// <summary>The first problems found in <paramref name="map"/>'s keys: nodes, edge ends, aliases, decision records, override targets.</summary>
    /// <param name="map">The checked map, keys as they would be stored.</param>
    /// <param name="egress">The egress scrubber.</param>
    /// <returns>SND-CONTEXT-262 naming each key path (the first ten) and the rule, or null when every key is clean.</returns>
    public static Error? Check(MapImport map, IEgressScrubber egress) => null;   // red: the real screen follows

    /// <summary>Builds the scrubber from the scope's settings and runs <see cref="Check(MapImport, IEgressScrubber)"/>.</summary>
    /// <param name="map">The checked map.</param>
    /// <param name="scope">The caller's scope (its settings hold the extra patterns).</param>
    /// <param name="scrubbers">The scrubber factory.</param>
    /// <returns>The refusal, the settings or pattern error, or null when every key is clean.</returns>
    public static Error? Refusal(MapImport map, ContextScope scope, IScrubberFactory scrubbers) => null;   // red: the real screen follows
}
