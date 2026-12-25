using Aw.Context.Core.Vectors;
using Aw.Context.Testing.Vectors;
using Aw.Kernel;

namespace Aw.Context.Tests.SynthesizeConcepts;

/// <summary>The fake dot-product scan, counting its calls.</summary>
internal sealed class CountingVectorScan : IVectorScan
{
    private readonly FakeVectorScan _inner = new();

    public int Calls { get; private set; }

    public Result<IReadOnlyList<VectorHit>> Top(VectorMatrix matrix, ReadOnlyMemory<float> query, ReadOnlyMemory<bool> mask, int count)
    {
        Calls++;
        return _inner.Top(matrix, query, mask, count);
    }
}
