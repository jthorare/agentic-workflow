namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Hook port for the Chaos Time Strip to hold, delay, drop, or duplicate forwarded workshop requests.</summary>
public interface IWorkshopRequestGate
{
    /// <summary>Decides how the proxy handles a single authenticated request before forwarding it upstream.</summary>
    /// <param name="request">The incoming request summary.</param>
    /// <param name="cancellationToken">Cancels waiting when the proxy stops or the caller disconnects.</param>
    /// <returns>The chaos action to apply.</returns>
    public ValueTask<WorkshopGateDecision> Evaluate(WorkshopGateRequest request, CancellationToken cancellationToken);
}
