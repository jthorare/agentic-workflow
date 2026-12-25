using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Records;
using Aw.Context.Core.Sources;

namespace Aw.Context.Features.SyncSources;

/// <summary>What the last concept synthesis run that finished (no code, no group left without a name) saw, and what it counted: a run that sees the same has nothing to do.</summary>
/// <param name="Seen">The <see cref="Digest"/> of the records and the grouping settings it ran on.</param>
/// <param name="Watermark">The highest embedding sequence it read: a vector above it is new.</param>
/// <param name="Groups">How many groups it found.</param>
/// <param name="Covered">How many records sit in them.</param>
/// <param name="Embedded">How many live records had a vector.</param>
internal sealed record FinishedRun(string Seen, long Watermark, int Groups, int Covered, int Embedded)
{
    // why: raise it when the grouper itself changes, so every store is grouped once more by the new code
    private const string Format = "1";

    /// <summary>A hash of everything but the vectors that decides the groups: which records a model may read, their version and text, and the grouper's knobs.</summary>
    /// <param name="live">The records the run may read.</param>
    /// <param name="grouping">The grouper's knobs.</param>
    /// <returns>Lowercase hex sha256.</returns>
    public static string Digest(IEnumerable<StoredRecord> live, GroupingSettings grouping)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Line(string line) => hash.AppendData(Encoding.UTF8.GetBytes(line));
        Line(string.Create(CultureInfo.InvariantCulture, $"{grouping.Neighbours}\t{grouping.MinCosine:R}\t{grouping.MaxGroup}\t{grouping.MinRecords}\t{grouping.MinSources}\t{grouping.SplitStep:R}\n"));
        foreach (var record in live.OrderBy(r => r.Key.Value, StringComparer.Ordinal))
        {
            // why the text hash: a text that changed has no vector until it is embedded again, even when its source kept the version
            Line($"{record.Key.Value}\t{record.Version.Value}\t{record.Source.Value}\t{record.TextHash}\n");
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>The run as the text a cursor keeps.</summary>
    /// <returns>The cursor.</returns>
    public SourceCursor ToCursor() => SourceCursor.From(string.Create(CultureInfo.InvariantCulture, $"{Format} {Seen} {Watermark} {Groups} {Covered} {Embedded}"));

    /// <summary>Reads a kept run back.</summary>
    /// <param name="cursor">The cursor, or null when none is kept.</param>
    /// <returns>The run, or null for none, another format or a text that isn't one.</returns>
    public static FinishedRun? Read(SourceCursor? cursor)
    {
        var parts = cursor?.Value.Split(' ') ?? [];
        return parts.Length == 6 && string.Equals(parts[0], Format, StringComparison.Ordinal)
            && parts.Skip(2).Select(Number).OfType<long>().ToList() is [var watermark, var groups, var covered, var embedded]
                ? new FinishedRun(parts[1], watermark, (int)groups, (int)covered, (int)embedded)
                : null;
    }

    private static long? Number(string text) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
}
