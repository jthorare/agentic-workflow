using Aw.Context.Core.Linear;
using Aw.Kernel;

namespace Aw.Context.Testing.Records;

/// <summary>The <see cref="ILinearProjectUpdates"/> over one scripted answer, counting the calls. A test sets <see cref="Answer"/> (updates, or an error to fail with).</summary>
public sealed class FakeLinearProjectUpdates : ILinearProjectUpdates
{
    private int _calls;

    /// <summary>What the read answers.</summary>
    public Result<IReadOnlyList<LinearProjectUpdateRow>> Answer { get; set; } = Array.Empty<LinearProjectUpdateRow>();

    /// <summary>How many times Linear was asked.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> Fetch(LinearSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _ = Interlocked.Increment(ref _calls);
        return ValueTask.FromResult(Answer);
    }
}
