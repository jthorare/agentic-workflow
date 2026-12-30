using Aw.Kernel;
using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Loopback-only authenticated OTLP/HTTP JSON receiver on '127.0.0.1:&lt;port&gt;'.</summary>
internal sealed class LoopbackOtelReceiver : IWorkshopOtelReceiver
{
    private readonly int _capacity;

    internal LoopbackOtelReceiver(int capacity = WorkshopSpanRingBuffer.DefaultCapacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _capacity = capacity;
    }

    public ValueTask<Result<WorkshopOtelHandle>> Start(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        _ = new WorkshopXRayCorrelator(new WorkshopSpanRingBuffer(_capacity));
        throw new NotSupportedException("red: LoopbackOtelReceiver.Start not yet implemented");
    }
}
