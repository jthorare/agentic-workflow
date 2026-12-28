namespace Aw.Sindri.Core.Billing;

/// <summary>
/// Port for enqueuing proxied LLM API call telemetry records.
/// </summary>
public interface IProxyCallWriter
{
    /// <summary>Enqueues a proxy call record for single-writer batched persistence.</summary>
    public ValueTask EnqueueProxyCallAsync(ProxyCallRecord record, CancellationToken cancellationToken = default);
}
