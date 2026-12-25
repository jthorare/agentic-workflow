using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>The memory brake (L31, #6342): a start by a workflow waits while the computer is low on memory.</summary>
internal sealed class MemoryHold
{
    public MemoryHold(Func<CancellationToken, ValueTask<long?>> available, Func<CancellationToken, ValueTask<long>> needed, TimeProvider time) => throw new NotSupportedException();

    public ValueTask<Error?> Ask(LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();
}
