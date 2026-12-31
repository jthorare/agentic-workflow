using Aw.Workshop.Core.Proxy;

namespace Aw.Workshop.Tests.Proxy;

internal sealed class TestRequestGate(Func<WorkshopGateRequest, CancellationToken, ValueTask<WorkshopGateDecision>> decide) : IWorkshopRequestGate
{
    public ValueTask<WorkshopGateDecision> Evaluate(WorkshopGateRequest request, CancellationToken cancellationToken) =>
        decide(request, cancellationToken);
}
