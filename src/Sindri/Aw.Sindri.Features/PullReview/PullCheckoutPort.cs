using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.PullReview;

internal sealed class PullCheckoutPort : IPullCheckoutPort
{
    public ValueTask<Result<PullCheckout>> Fetch(string pull, CancellationToken cancellationToken) => throw new NotSupportedException();
}
