using Aw.Workshop.Core.Chaos;
using Aw.Workshop.Core.Proxy;

namespace Aw.Workshop.Infrastructure.Chaos;

/// <summary>Applies the rules of an <see cref="IChaosScheduleEngine"/> to the requests that the loopback proxy forwards.</summary>
/// <remarks>The engine itself waits for a delay or a barrier. A refused request and a full queue drop the request, so neither reaches the app.</remarks>
/// <param name="engine">The rules. Proxies that share one engine share its barriers.</param>
/// <param name="upstream">The address of the app, which the engine's trust policy classifies.</param>
#pragma warning disable MA0182 // why: no Workshop run sets a gate yet; the tests reach it via InternalsVisibleTo
internal sealed class ChaosRequestGate(IChaosScheduleEngine engine, Uri upstream) : IWorkshopRequestGate
{
    private readonly IChaosScheduleEngine _engine = engine ?? throw new ArgumentNullException(nameof(engine));
    private readonly Uri _upstream = upstream ?? throw new ArgumentNullException(nameof(upstream));

    /// <inheritdoc />
    public async ValueTask<WorkshopGateDecision> Evaluate(WorkshopGateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var outcome = await _engine.EvaluateAsync(new ChaosRequest(request.Method, request.Path, _upstream), cancellationToken).ConfigureAwait(false);
        return outcome.Disposition switch
        {
            ChaosDisposition.PassThrough or ChaosDisposition.Delayed or ChaosDisposition.HeldAndReleased => WorkshopGateDecision.Allow(),
            ChaosDisposition.Duplicated => WorkshopGateDecision.Duplicate(outcome.DeliveryCount),
            ChaosDisposition.Dropped or ChaosDisposition.Refused or ChaosDisposition.QueueFull or _ => WorkshopGateDecision.Drop(),
        };
    }
}
#pragma warning restore MA0182
