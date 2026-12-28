using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.PrCheckout;

/// <summary>Gives each call its own scope, as the card reads need one.</summary>
/// <param name="call">Runs one call on a port of its own scope.</param>
internal sealed class ScopedPullCheckoutPort(Func<Func<IPullCheckoutPort, ValueTask<Result<PullCheckout>>>, ValueTask<Result<PullCheckout>>> call) : IPullCheckoutPort
{
    public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken) => call(port => port.Fetch(pull, run, cancellationToken));

    public ValueTask<Result<PullCheckout>> Look(string? pull, WorkflowRunId run, CancellationToken cancellationToken) => call(port => port.Look(pull, run, cancellationToken));
}
