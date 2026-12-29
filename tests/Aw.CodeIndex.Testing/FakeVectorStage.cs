using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.Kernel;

namespace Aw.CodeIndex.Testing;

/// <summary>The staged vectors in memory: the dictionary is the store's, so a later stage of the repo finds what an earlier one kept.</summary>
internal sealed class FakeVectorStage(Dictionary<(string Model, string Hash), ReadOnlyMemory<float>> kept, Action release) : IVectorStage
{
    public ValueTask<Result<IReadOnlyDictionary<string, ReadOnlyMemory<float>>>> Find(string model, IReadOnlyList<string> hashes, CancellationToken cancellationToken)
        => ValueTask.FromResult(Results.Success<IReadOnlyDictionary<string, ReadOnlyMemory<float>>>(
            hashes.Distinct(StringComparer.Ordinal).Where(h => kept.ContainsKey((model, h))).ToDictionary(static h => h, h => kept[(model, h)], StringComparer.Ordinal)));

    public ValueTask<Result<Unit>> Add(IReadOnlyList<StagedVector> vectors, CancellationToken cancellationToken)
    {
        foreach (var vector in vectors)
        {
            kept[(vector.Model, vector.TextHash)] = vector.Vector;
        }

        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    public ValueTask<Result<Unit>> Clear(CancellationToken cancellationToken)
    {
        kept.Clear();
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    public ValueTask DisposeAsync()
    {
        release();
        return ValueTask.CompletedTask;
    }
}
