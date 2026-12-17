using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>The owner settles a decision from Home (issue 5251).</summary>
internal sealed class ActOnDecisionService : IService<ActOnDecisionRequest, ActOnDecisionResponse>
{
    public ValueTask<Result<ActOnDecisionResponse>> Handle(ActOnDecisionRequest request, CancellationToken cancellationToken) => throw new NotSupportedException("a decision is not settled from Home yet");
}
