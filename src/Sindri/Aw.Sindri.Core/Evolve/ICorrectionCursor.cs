using Aw.Kernel;

namespace Aw.Sindri.Core.Evolve;

/// <summary>How far the correction miner has read the local outcome log.</summary>
internal interface ICorrectionCursor
{
    /// <summary>Reads the cursor.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The last sequence ingested, 0 before the first pass.</returns>
    public ValueTask<Result<long>> Read(CancellationToken cancellationToken);

    /// <summary>Moves the cursor; called only after every proposal of the page is saved.</summary>
    /// <param name="sequence">The last sequence ingested.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Unit, or the write's error.</returns>
    public ValueTask<Result<Unit>> Advance(long sequence, CancellationToken cancellationToken);
}
