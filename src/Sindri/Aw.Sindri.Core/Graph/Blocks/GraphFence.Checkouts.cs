using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

// The pull request checkout of a test run: a fetch writes into the person's checkout, so none is made.
public static partial class GraphFence
{
    /// <summary>Wraps the pull request checkout port: a test run reads the pull request and fetches nothing.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IPullCheckoutPort Checkouts(IPullCheckoutPort live) => new FencedCheckouts(live);

    private sealed class FencedCheckouts(IPullCheckoutPort live) : IPullCheckoutPort
    {
        public ValueTask<Result<PullCheckout>> Fetch(string? pull, WorkflowRunId run, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.Fetch(pull, run, cancellationToken);
            }

            GraphTestRecorder.Record($"would have: fetch the head of {pull ?? "the card's pull request"} into its checkout");
            return live.Look(pull, run, cancellationToken);
        }

        public ValueTask<Result<PullCheckout>> Look(string? pull, WorkflowRunId run, CancellationToken cancellationToken) => live.Look(pull, run, cancellationToken);
    }
}
