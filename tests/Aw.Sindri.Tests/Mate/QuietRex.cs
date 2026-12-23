using Aw.Kernel;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Tests.Mate;

/// <summary>A Rex that places no Mate block and answers the presence question as given; null is a Rex that doesn't answer in time.</summary>
internal sealed class QuietRex(bool? presence) : IMateRexHost
{
    public int Stops { get; private set; }

    public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult<MateRexBlock?>(null);

    public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult(presence);

    public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<MateRexBlock?>>((MateRexBlock?)null);

    public ValueTask Stop(CancellationToken cancellationToken)
    {
        Stops++;
        return ValueTask.CompletedTask;
    }
}
