using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Microsoft.Extensions.DependencyInjection;
using Results = Aw.Kernel.Results;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>The pull-request index is scoped and the block list lives as long as the host, so each read takes a scope of its own. With no index registered the answer is "not known".</summary>
/// <param name="root">The host's provider.</param>
internal sealed class ScopedOpenPrIndex(IServiceProvider root) : IOpenPrIndex
{
    public async ValueTask<Result<IReadOnlyDictionary<string, ClosedPull>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken)
    {
        var scope = root.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return scope.ServiceProvider.GetService<IOpenPrIndex>() is { } index
                ? await index.Closed(prs, cancellationToken).ConfigureAwait(false)
                : Results.Success<IReadOnlyDictionary<string, ClosedPull>?>(value: null);
        }
    }
}
