using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.PrCheckout;

/// <summary>Gives each fetch its own scope, as the card reads need one.</summary>
/// <param name="fetch">Runs one fetch in a scope.</param>
internal sealed class ScopedPullCheckoutPort(Func<string?, WorkflowRunId, CancellationToken, ValueTask<Result<PullCheckout>>> fetch) : IPullCheckoutPort
{
    public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken) => fetch(pull, run, cancellationToken);
}
