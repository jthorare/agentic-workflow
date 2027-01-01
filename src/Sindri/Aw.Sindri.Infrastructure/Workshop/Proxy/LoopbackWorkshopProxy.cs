using System.Net;
using System.Security.Cryptography;
using Aw.Redaction;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

/// <summary>Loopback reverse-proxy front door and PostHog stand-in for workshop web servers.</summary>
/// <param name="clock">Time provider used for traffic timestamps and chaos gate delays.</param>
/// <param name="redactor">Optional redactor used to scrub traffic paths and PostHog event names.</param>
internal sealed class LoopbackWorkshopProxy(TimeProvider clock, IRedactor? redactor = null) : IWorkshopProxy
{
    private readonly TimeProvider _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    private readonly IRedactor _redactor = redactor ?? Redactor.Default;

    public async ValueTask<WorkshopProxyHandle> Start(WorkshopProxyOptions options, CancellationToken cancellationToken)
    {
        Validate(options);
        cancellationToken.ThrowIfCancellationRequested();
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        LoopbackPostHogStandIn? postHog = null;
        ProxyServer? proxy = null;
        ProxySession? session = null;
        try
        {
#pragma warning disable CA2000 // Ownership transfers to WorkshopProxyHandle on success; finally disposes any remaining instance on failure.
            postHog = new LoopbackPostHogStandIn(_redactor, options.PostHogPort);
            proxy = new ProxyServer(options, token, _clock, _redactor);
            session = new ProxySession(proxy, postHog);
#pragma warning restore CA2000
            proxy = null;
            postHog = null;
            var endpoints = new WorkshopProxyEndpoints(session.ProxyPort, session.PostHogPort, token);
            var handle = new WorkshopProxyHandle(endpoints, session.TrafficSnapshot, session.PostHogEventsSnapshot, session);
            session = null;
            return handle;
        }
        finally
        {
            if (session is not null)
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }

            if (proxy is not null)
            {
                await proxy.DisposeAsync().ConfigureAwait(false);
            }

            if (postHog is not null)
            {
                await postHog.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static void Validate(WorkshopProxyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.UpstreamPort is < 1 or > 65_535)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "UpstreamPort must be between 1 and 65535");
        }

        if (!IsValidLoopbackHost(options.UpstreamHost))
        {
            throw new ArgumentException("UpstreamHost must be a valid loopback host without whitespace or control characters", nameof(options));
        }

        if (options.TrafficCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "TrafficCapacity must be at least 1");
        }

        if (options.ProxyPort is < 0 or > 65_535 || options.PostHogPort is < 0 or > 65_535)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Listen ports must be between 0 and 65535");
        }
    }

    private static bool IsValidLoopbackHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host) || host.Any(static c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return false;
        }

        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var unbracketed = host.Length >= 2 && host[0] == '[' && host[^1] == ']' ? host[1..^1] : host;
        return IPAddress.TryParse(unbracketed, out var ip) && IPAddress.IsLoopback(ip);
    }
}
