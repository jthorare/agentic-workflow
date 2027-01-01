using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>
/// Owns the optional per-run loopback OTLP receiver and reverse-proxy front door (with PostHog stand-in) for a <see cref="WorkshopLiveRun"/>.
/// Masks both per-run tokens in <see cref="WorkshopMask"/> and always disposes both listeners on stop, failure, crash, or disposal.
/// </summary>
internal sealed class WorkshopRunObservers(IWorkshopProxy? proxyFactory, IWorkshopOtelReceiver? otelFactory) : IDisposable
{
    private readonly Lock _gate = new();
    private WorkshopOtelHandle? _otel;
    private WorkshopProxyHandle? _proxy;
    private WorkshopRunTelemetry? _finalTelemetry;
    private bool _stopped;

    /// <summary>Loopback front-door URL while the proxy is running, or null. Never contains the proxy auth token.</summary>
    internal string? FrontDoorUrl { get { lock (_gate) { return _proxy?.FrontDoorUrl; } } }

    /// <summary>Loopback OTLP/HTTP endpoint URL while the receiver is running, or null. Never contains the bearer token.</summary>
    internal string? OtelEndpoint { get { lock (_gate) { return _otel?.Endpoint; } } }

    /// <summary>Starts the optional OTLP receiver and reverse proxy before any step process launches.</summary>
    /// <param name="steps">The pre-allocated live steps for the run.</param>
    /// <param name="mask">The run's output scrubber; receives both per-run tokens so stdout/stderr cannot leak them.</param>
    /// <param name="cancellationToken">Cancels startup when the run closes.</param>
    internal async Task StartAsync(IReadOnlyList<WorkshopLiveStep> steps, WorkshopMask mask, CancellationToken cancellationToken)
    {
        WorkshopOtelHandle? otel = null;
        WorkshopProxyHandle? proxy = null;
        try
        {
            otel = await StartOtelAsync(mask, cancellationToken).ConfigureAwait(false);
            if (PrimaryHttpPort(steps) is { } port)
            {
                proxy = await StartProxyAsync(port, mask, cancellationToken).ConfigureAwait(false);
            }

            if (AttachOrReject(otel, proxy))
            {
                (otel, proxy) = (null, null);
            }
        }
        finally
        {
            await DisposePairAsync(proxy, otel).ConfigureAwait(false);
        }
    }

    /// <summary>Returns the observability and PostHog environment variables to inject into step processes.</summary>
    internal IReadOnlyDictionary<string, string>? EnvironmentVariables()
    {
        WorkshopOtelHandle? otel;
        WorkshopProxyHandle? proxy;
        lock (_gate)
        {
            (otel, proxy) = (_otel, _proxy);
        }

        if (otel is null && proxy is null)
        {
            return null;
        }

        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        if (otel is not null)
        {
            env["OTEL_EXPORTER_OTLP_ENDPOINT"] = otel.Endpoint;
            env["OTEL_EXPORTER_OTLP_PROTOCOL"] = "http/json";
            env["OTEL_EXPORTER_OTLP_HEADERS"] = $"Authorization=Bearer {otel.Token}";
            env["OTEL_CODE_ATTRIBUTES"] = "true";
            env["VITE_LOCAL_DEV_TRACE_PER_REQUEST"] = "true";
        }

        if (proxy is not null)
        {
            env["POSTHOG_HOST"] = proxy.PostHogUrl;
            env["VITE_PUBLIC_POSTHOG_HOST"] = proxy.PostHogUrl;
            env["NEXT_PUBLIC_POSTHOG_HOST"] = proxy.PostHogUrl;
        }

        return env;
    }

    /// <summary>Reads the active proxy front-door and bootstrap URLs while running, or null once stopped.</summary>
    internal WorkshopFrontDoor? ReadFrontDoor()
    {
        lock (_gate)
        {
            return _proxy is { } proxy ? new WorkshopFrontDoor(proxy.FrontDoorUrl, proxy.BootstrapUrl) : null;
        }
    }

    /// <summary>Reads live telemetry while active, or the last captured snapshot after shutdown.</summary>
    internal WorkshopRunTelemetry? ReadTelemetry()
    {
        lock (_gate)
        {
            if (_proxy is null && _otel is null)
            {
                return _finalTelemetry;
            }

            return new WorkshopRunTelemetry(
                _proxy?.FrontDoorUrl,
                _otel?.Endpoint,
                _proxy?.TrafficSnapshot() ?? [],
                _otel?.Correlator);
        }
    }

    /// <summary>Stops and disposes both listeners, capturing a final read-only snapshot first.</summary>
    internal async Task StopAsync()
    {
        WorkshopProxyHandle? proxy;
        WorkshopOtelHandle? otel;
        lock (_gate)
        {
            _stopped = true;
            if (_proxy is not null || _otel is not null)
            {
                _finalTelemetry = new WorkshopRunTelemetry(
                    FrontDoorUrl: null,
                    OtelEndpoint: null,
                    _proxy?.TrafficSnapshot() ?? [],
                    _otel?.Correlator);
            }

            (proxy, otel) = (_proxy, _otel);
            (_proxy, _otel) = (null, null);
        }

        await DisposePairAsync(proxy, otel).ConfigureAwait(false);
    }

    public void Dispose()
    {
        try
        {
#pragma warning disable RS0030 // why: IDisposable.Dispose must synchronously release loopback proxy/OTLP sockets with a bounded timeout when StopAll/End was not awaited
            _ = Task.Run(StopAsync).Wait(TimeSpan.FromSeconds(5));
#pragma warning restore RS0030
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _ = e.HResult;
        }
    }

    private async Task<WorkshopOtelHandle?> StartOtelAsync(WorkshopMask mask, CancellationToken cancellationToken)
    {
        if (otelFactory is null)
        {
            return null;
        }

        var result = await otelFactory.Start(cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            return null;
        }

        mask.Hide([result.Value.Token]);
        return result.Value;
    }

    private async Task<WorkshopProxyHandle?> StartProxyAsync(int port, WorkshopMask mask, CancellationToken cancellationToken)
    {
        if (proxyFactory is null)
        {
            return null;
        }

        try
        {
            var handle = await proxyFactory.Start(new WorkshopProxyOptions(port), cancellationToken).ConfigureAwait(false);
            mask.Hide([handle.Token]);
            return handle;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _ = e.HResult;
            return null;
        }
    }

    private bool AttachOrReject(WorkshopOtelHandle? otel, WorkshopProxyHandle? proxy)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return false;
            }

            (_otel, _proxy) = (otel, proxy);
            return true;
        }
    }

    private static int? PrimaryHttpPort(IReadOnlyList<WorkshopLiveStep> steps) =>
        steps.FirstOrDefault(static s => s.Step.Open && s.Port is not null)?.Port
        ?? steps.FirstOrDefault(static s => s.Step.Kind == WorkshopStepKind.Server && s.Port is not null)?.Port;

    private static async ValueTask DisposePairAsync(WorkshopProxyHandle? proxy, WorkshopOtelHandle? otel)
    {
        if (proxy is not null)
        {
            try
            {
                await proxy.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _ = e.HResult;
            }
        }

        if (otel is not null)
        {
            try
            {
                await otel.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _ = e.HResult;
            }
        }
    }
}
