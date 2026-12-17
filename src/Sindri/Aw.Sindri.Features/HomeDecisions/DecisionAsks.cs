using Aw.Kernel;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>Reads what a person needs to settle a decision (issue 5251).</summary>
internal sealed class DecisionAsks : IHomeAskReader
{
    public ValueTask<Result<HomeAsk?>> Read(HomeRow row, CancellationToken cancellationToken) => throw new NotSupportedException("the decision's ask is not read yet");
}
