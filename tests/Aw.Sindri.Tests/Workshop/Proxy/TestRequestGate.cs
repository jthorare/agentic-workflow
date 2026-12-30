using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Tests.Workshop.Proxy;

internal sealed class TestRequestGate(Func<WorkshopGateRequest, CancellationToken, ValueTask<WorkshopGateDecision>> decide) : IWorkshopRequestGate
{
    public ValueTask<WorkshopGateDecision> Evaluate(WorkshopGateRequest request, CancellationToken cancellationToken) =>
        decide(request, cancellationToken);
}
