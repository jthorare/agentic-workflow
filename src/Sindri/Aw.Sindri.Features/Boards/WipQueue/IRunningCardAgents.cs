using Aw.Kernel;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>Reads which board cards have an agent now.</summary>
internal interface IRunningCardAgents
{
    /// <summary>The launches of board cards that run, and every one asked for since <paramref name="since"/>, also when it has failed.</summary>
    /// <param name="since">The oldest request that counts for a launch that doesn't run.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The launches.</returns>
    public ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Read(DateTimeOffset since, CancellationToken cancellationToken);
}
