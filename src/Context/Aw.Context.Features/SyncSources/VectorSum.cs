namespace Aw.Context.Features.SyncSources;

/// <summary>A running sum of vectors of one dimension, so a mean needs no list of them.</summary>
/// <param name="dimension">The dimension.</param>
internal sealed class VectorSum(int dimension)
{
    private readonly double[] _sum = new double[dimension];

    /// <summary>Adds one vector.</summary>
    /// <param name="vector">The vector, of the sum's dimension.</param>
    public void Add(ReadOnlySpan<float> vector)
    {
        if (vector.Length != _sum.Length)
        {
            throw new ArgumentException("every vector must have the dimension of the sum", nameof(vector));
        }

        for (var d = 0; d < _sum.Length; d++)
        {
            _sum[d] += vector[d];
        }
    }

    /// <summary>The direction of the sum, which is the mean's.</summary>
    /// <returns>The L2-normalised vector, or null when the vectors cancel out.</returns>
    public float[]? Unit()
    {
        var norm = Math.Sqrt(_sum.Sum(v => v * v));
        return norm <= 0 ? null : Array.ConvertAll(_sum, v => (float)(v / norm));
    }
}
