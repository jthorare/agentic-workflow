using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Records;
using Aw.Kernel;

namespace Aw.Context.Features.SyncSources;

/// <summary>Reads the vector of every live record, the mean of its chunks' vectors. Only a running sum per record is kept, never the chunk vectors: a store holds several per record.</summary>
/// <param name="records">The record store.</param>
internal sealed class LiveVectors(IRecordStore records)
{
    private const int Page = 1_000;

    /// <summary>Reads the whole chunk space.</summary>
    /// <param name="live">The records to read, by key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The vectors in record order, and the highest embedding sequence seen; a record without a vector has none.</returns>
    public async ValueTask<Result<(List<RecordVector> Vectors, long Watermark)>> Read(Dictionary<string, StoredRecord> live, CancellationToken cancellationToken)
    {
        var sums = new Dictionary<(string Record, string Model, int Dimension), VectorSum>();
        (string Model, int Dimension) newest = ("", 0);
        long after = 0;
        while (true)
        {
            var page = await records.Vectors(VectorSpace.Chunk, after, Page, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            if (page.Value.Count == 0)
            {
                return (Means(sums, newest, live), after);
            }

            foreach (var vector in page.Value.Select(r => r.Vector))
            {
                if (ChunkKey.TryParse(vector.Key, out var chunk) && live.ContainsKey(chunk.Record.Value))
                {
                    newest = (vector.Model, vector.Vec.Length);
                    Add(sums, (chunk.Record.Value, vector.Model, vector.Vec.Length), vector.Vec.Span);
                }
            }

            after = page.Value[^1].Seq;
        }
    }

    private static void Add(Dictionary<(string Record, string Model, int Dimension), VectorSum> sums, (string Record, string Model, int Dimension) key, ReadOnlySpan<float> vector)
    {
        if (!sums.TryGetValue(key, out var sum))
        {
            sums[key] = sum = new VectorSum(key.Dimension);
        }

        sum.Add(vector);
    }

    // why: after a model change the newest vectors set the space; a record that only has vectors of another model or size is pending until it is embedded again
    private static List<RecordVector> Means(Dictionary<(string Record, string Model, int Dimension), VectorSum> sums, (string Model, int Dimension) newest, Dictionary<string, StoredRecord> live)
    {
        var vectors = new List<RecordVector>();
        foreach (var (key, sum) in sums.Where(s => (s.Key.Model, s.Key.Dimension) == newest).OrderBy(s => s.Key.Record, StringComparer.Ordinal))
        {
            if (sum.Unit() is { } unit)
            {
                vectors.Add(new RecordVector(key.Record, live[key.Record].Version.Value, live[key.Record].Source.Value, unit));
            }
        }

        return vectors;
    }
}
