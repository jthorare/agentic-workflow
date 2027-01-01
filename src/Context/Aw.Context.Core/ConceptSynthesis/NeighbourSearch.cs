using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Aw.Context.Core.Vectors;
using Aw.Kernel;

namespace Aw.Context.Core.ConceptSynthesis;

/// <summary>
/// Finds each record's nearest rows. With the lists of the last grouping, a record whose vector is the same is compared only with the new and changed ones; it is compared with
/// all of them again only when a record of its own list is gone or changed, because the next nearest one is not in the list. The result is the same as without the last lists.
/// </summary>
internal static class NeighbourSearch
{
    /// <summary>Finds the lists.</summary>
    /// <param name="records">The record vectors, one per record key, all of one dimension and in record order (so ties fall the same way in each grouping).</param>
    /// <param name="settings">The knobs.</param>
    /// <param name="scan">The vector scan.</param>
    /// <param name="last">The lists of the last grouping, or null for none.</param>
    /// <returns>The lists; the scan's error when it fails, or SND-CONTEXT-232 when the vectors differ in dimension.</returns>
    public static Result<NeighbourLists> Find(IReadOnlyList<RecordVector> records, GroupingSettings settings, IVectorScan scan, NeighbourLists? last)
    {
        var dim = records[0].Vector.Length;
        if (records.Any(r => r.Vector.Length != dim))
        {
            return ContextErrors.VectorScanInvalid.With("every record vector must have the same dimension");
        }

        var prints = records.Select(r => Print(r.Vector.Span)).ToArray();
        var known = Known(records, prints, last?.Neighbours == settings.Neighbours ? last : null, out var changed);
        var all = Matrix(records, [.. Enumerable.Range(0, records.Count)]);
        // why: with no list to join them to (the first grouping), the changed rows are all rows, and a second copy of them is not needed
        var fresh = (Matrix: Matrix(records, known.Any(k => k is not null) ? changed : []), Rows: changed);
        var count = Math.Clamp(settings.Neighbours + 1, 1, Math.Min(records.Count, 1000));
        var lists = new IReadOnlyList<Neighbour>[records.Count];
        for (var row = 0; row < lists.Length; row++)
        {
            var found = known[row] is { } list ? Joined(list, fresh, records[row], scan, count) : Scanned(all, records[row], scan, count);
            if (found.IsError)
            {
                return found.Error;
            }

            lists[row] = found.Value;
        }

        return new NeighbourLists(settings.Neighbours, all.Keys, prints, lists);
    }

    // Each row's list from the last grouping in this one's row numbers, or null when the row must be compared with every other one; 'changed' gets the rows that are new or have another vector.
    private static IReadOnlyList<Neighbour>?[] Known(IReadOnlyList<RecordVector> records, UInt128[] prints, NeighbourLists? last, out List<int> changed)
    {
        var known = new IReadOnlyList<Neighbour>?[records.Count];
        if (last is null)
        {
            changed = [.. Enumerable.Range(0, records.Count)];
            return known;
        }

        changed = [];
        var before = Enumerable.Range(0, last.Records.Count).ToDictionary(i => last.Records[i], StringComparer.Ordinal);
        var rows = Enumerable.Repeat(-1, before.Count).ToArray();
        for (var row = 0; row < records.Count; row++)
        {
            if (before.TryGetValue(records[row].Record, out var old) && last.Prints[old] == prints[row])
            {
                rows[old] = row;
            }
            else
            {
                changed.Add(row);
            }
        }

        for (var old = 0; old < rows.Length; old++)
        {
            if (rows[old] >= 0 && last.Lists[old].All(n => rows[n.Row] >= 0))
            {
                known[rows[old]] = [.. last.Lists[old].Select(n => n with { Row = rows[n.Row] })];
            }
        }

        return known;
    }

    // The kept list with the new and changed rows put in; the other rows stand as they did.
    private static Result<IReadOnlyList<Neighbour>> Joined(IReadOnlyList<Neighbour> list, (VectorMatrix Matrix, List<int> Rows) fresh, RecordVector record, IVectorScan scan, int count)
    {
        if (fresh.Rows.Count == 0)
        {
            return Kernel.Results.Success(list);
        }

        return Scanned(fresh.Matrix, record, scan, Math.Min(count, fresh.Rows.Count)).Map<IReadOnlyList<Neighbour>>(near =>
            [.. list.Concat(near.Select(n => n with { Row = fresh.Rows[n.Row] })).OrderByDescending(n => n.Score).ThenBy(n => n.Row).Take(count)]);
    }

    private static Result<IReadOnlyList<Neighbour>> Scanned(VectorMatrix matrix, RecordVector record, IVectorScan scan, int count) =>
        scan.Top(matrix, record.Vector, ReadOnlyMemory<bool>.Empty, count).Map<IReadOnlyList<Neighbour>>(hits => [.. hits.Select(h => new Neighbour(h.Row, h.Score))]);

    private static VectorMatrix Matrix(IReadOnlyList<RecordVector> records, List<int> rows)
    {
        var dim = records[0].Vector.Length;
        var data = new float[rows.Count * dim];
        for (var i = 0; i < rows.Count; i++)
        {
            records[rows[i]].Vector.CopyTo(data.AsMemory(i * dim, dim));
        }

        return new VectorMatrix(dim, data, [.. rows.Select(r => records[r].Record)]);
    }

    private static UInt128 Print(ReadOnlySpan<float> vector) => BinaryPrimitives.ReadUInt128LittleEndian(SHA256.HashData(MemoryMarshal.AsBytes(vector)));
}
