using System.Numerics;
using System.Runtime.InteropServices;
using Aw.Kernel;

namespace Aw.Embeddings;

/// <summary>A brute-force scan in this process: one dot product per row over <see cref="Vector{T}"/>, four rows side by side when no mask is set, a sorted top-k kept as it goes.</summary>
public sealed class ScanInProcess : IMatrixScan
{
    /// <inheritdoc />
    public Result<IReadOnlyList<ScanHit>> Top(ReadOnlyMemory<float> matrix, ReadOnlyMemory<float> query, ReadOnlyMemory<bool> mask, int count)
    {
        var dimension = query.Length;
        if (dimension == 0 || count < 1 || count > IMatrixScan.MaxCount || matrix.Length % dimension != 0)
        {
            return EmbeddingsErrors.VectorInvalid.With("the scan's query, matrix or count has the wrong size");
        }

        var rows = matrix.Length / dimension;
        if (mask.Length != 0 && mask.Length != rows)
        {
            return EmbeddingsErrors.VectorInvalid.With("the scan's mask does not have one flag per row");
        }

        var best = new BestRows(Math.Min(count, rows));
        var next = mask.Length == 0 ? OfferByFour(best, matrix.Span, query.Span) : 0;
        OfferOneByOne(best, matrix.Span, query.Span, mask.Span, next);
        return best.ToHits();
    }

    private static void OfferOneByOne(BestRows best, ReadOnlySpan<float> data, ReadOnlySpan<float> query, ReadOnlySpan<bool> flags, int first)
    {
        var rows = data.Length / query.Length;
        for (var row = first; row < rows; row++)
        {
            if (flags.Length == 0 || flags[row])
            {
                best.Offer(row, Dot(data.Slice(row * query.Length, query.Length), query));
            }
        }
    }

    // Scores the rows four at a time, as many as there are full fours, and says which row comes next. Each row has its own sum, added in the order Dot adds it, so a score is Dot's to the last bit;
    // the gain is that the processor works on four sums at once instead of waiting for one.
    private static int OfferByFour(BestRows best, ReadOnlySpan<float> data, ReadOnlySpan<float> query)
    {
        var dimension = query.Length;
        var fours = data.Length / dimension / 4;
        Span<float> scores = stackalloc float[4];
        for (var four = 0; four < fours; four++)
        {
            Dots(data.Slice(four * 4 * dimension, 4 * dimension), query, scores);
            for (var i = 0; i < scores.Length; i++)
            {
                best.Offer((four * 4) + i, scores[i]);
            }
        }

        return fours * 4;
    }

    private static void Dots(ReadOnlySpan<float> rows, ReadOnlySpan<float> query, Span<float> scores)
    {
        var q = MemoryMarshal.Cast<float, Vector<float>>(query);
        var a = MemoryMarshal.Cast<float, Vector<float>>(rows[..query.Length]);
        var b = MemoryMarshal.Cast<float, Vector<float>>(rows.Slice(query.Length, query.Length));
        var c = MemoryMarshal.Cast<float, Vector<float>>(rows.Slice(2 * query.Length, query.Length));
        var d = MemoryMarshal.Cast<float, Vector<float>>(rows.Slice(3 * query.Length, query.Length));
        Vector<float> sumA = Vector<float>.Zero, sumB = Vector<float>.Zero, sumC = Vector<float>.Zero, sumD = Vector<float>.Zero;
        for (var i = 0; i < q.Length; i++)
        {
            sumA += a[i] * q[i];
            sumB += b[i] * q[i];
            sumC += c[i] * q[i];
            sumD += d[i] * q[i];
        }

        (scores[0], scores[1], scores[2], scores[3]) = (Vector.Sum(sumA), Vector.Sum(sumB), Vector.Sum(sumC), Vector.Sum(sumD));
        for (var i = q.Length * Vector<float>.Count; i < query.Length; i++)
        {
            for (var row = 0; row < scores.Length; row++)
            {
                scores[row] += rows[(row * query.Length) + i] * query[i];
            }
        }
    }

    private static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var width = Vector<float>.Count;
        var sum = Vector<float>.Zero;
        var i = 0;
        for (; i <= a.Length - width; i += width)
        {
            sum += new Vector<float>(a[i..]) * new Vector<float>(b[i..]);
        }

        var total = Vector.Sum(sum);
        for (; i < a.Length; i++)
        {
            total += a[i] * b[i];
        }

        return total;
    }

    /// <summary>The best rows so far, kept sorted; strictly-greater insertion keeps an earlier row ahead of a later one with the same score.</summary>
    private sealed class BestRows(int capacity)
    {
        private readonly (int Row, float Score)[] _best = new (int, float)[capacity];
        private int _kept;

        public void Offer(int row, float score)
        {
            if (float.IsNaN(score) || (_kept == _best.Length && !(score > _best[_kept - 1].Score)))
            {
                return;
            }

            var at = _kept == _best.Length ? _kept - 1 : _kept++;
            while (at > 0 && _best[at - 1].Score < score)
            {
                _best[at] = _best[at - 1];
                at--;
            }

            _best[at] = (row, score);
        }

        public ScanHit[] ToHits() => [.. _best.Take(_kept).Select(b => new ScanHit(b.Row, b.Score))];
    }
}
