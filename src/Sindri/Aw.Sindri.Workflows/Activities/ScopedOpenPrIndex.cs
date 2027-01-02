using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>The pull-request index is scoped and the block list lives as long as the host, so the registration hands in a read that takes a scope of its own each time.</summary>
/// <param name="closed">One read of <see cref="IOpenPrIndex.Closed"/> in its own scope.</param>
internal sealed class ScopedOpenPrIndex(Func<IReadOnlyList<string>, CancellationToken, ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>>> closed) : IOpenPrIndex
{
    public ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken) => closed(prs, cancellationToken);
}
