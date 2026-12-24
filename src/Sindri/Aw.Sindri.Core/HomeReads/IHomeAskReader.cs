using Aw.Kernel;
using Aw.Sindri.Core.Home;

namespace Aw.Sindri.Core.HomeReads;

/// <summary>Reads what a person needs to settle a decision row (issue 5251).</summary>
public interface IHomeAskReader
{
    /// <summary>The ask of <paramref name="row"/>, built from its source as it is now.</summary>
    /// <param name="row">The row, as the caller may see it (cut it first, <see cref="HomeSessionCut.For"/>).</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The ask, null for a row that is not a decision, or a failed read's error.</returns>
    public ValueTask<Result<HomeAsk?>> Read(HomeRow row, CancellationToken cancellationToken);
}
