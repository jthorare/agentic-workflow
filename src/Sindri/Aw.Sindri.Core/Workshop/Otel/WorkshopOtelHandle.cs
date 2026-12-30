namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>
/// A live handle to an authenticated local OTLP/HTTP JSON receiver started for a workshop run.
/// Provides the OTel environment variables to inject into child apps, the X-Ray correlator over the receiver's
/// bounded span ring, and clean async shutdown on disposal.
/// </summary>
public sealed class WorkshopOtelHandle : IAsyncDisposable
{
    private readonly Func<ValueTask> _dispose;
    private int _disposed;

    /// <summary>Creates a receiver handle.</summary>
    /// <param name="port">The bound loopback port on '127.0.0.1'.</param>
    /// <param name="token">The per-receiver bearer token.</param>
    /// <param name="correlator">The X-Ray correlator backed by this receiver's span ring.</param>
    /// <param name="dispose">Callback invoked once on <see cref="DisposeAsync"/> to stop the listener.</param>
    public WorkshopOtelHandle(int port, string token, IWorkshopXRayCorrelator correlator, Func<ValueTask> dispose)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(port, 0);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(correlator);
        ArgumentNullException.ThrowIfNull(dispose);
        Port = port;
        Endpoint = $"http://127.0.0.1:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        Token = token;
        Correlator = correlator;
        _dispose = dispose;
    }

    /// <summary>The loopback OTLP endpoint ('http://127.0.0.1:&lt;port&gt;').</summary>
    public string Endpoint { get; }

    /// <summary>The bound loopback port.</summary>
    public int Port { get; }

    /// <summary>The cryptographic bearer token required on 'POST /v1/traces'.</summary>
    public string Token { get; }

    /// <summary>The X-Ray correlator reading spans ingested by this receiver.</summary>
    public IWorkshopXRayCorrelator Correlator { get; }

    /// <summary>Builds the OpenTelemetry environment variables for child processes talking to this receiver.</summary>
    /// <returns>A dictionary containing 'OTEL_EXPORTER_OTLP_ENDPOINT', 'OTEL_EXPORTER_OTLP_PROTOCOL', and 'OTEL_EXPORTER_OTLP_HEADERS'.</returns>
    public IReadOnlyDictionary<string, string> EnvironmentVariables() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["OTEL_EXPORTER_OTLP_ENDPOINT"] = Endpoint,
        ["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/json",
        ["OTEL_EXPORTER_OTLP_HEADERS"] = $"authorization=Bearer {Token}",
    };

    /// <summary>Stops the local listener and releases its loopback socket.</summary>
    /// <returns>A task that completes when the listener has stopped.</returns>
    public ValueTask DisposeAsync() =>
        Interlocked.Exchange(ref _disposed, 1) == 0 ? _dispose() : ValueTask.CompletedTask;
}
