using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Workshop.Otel;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>
/// Asks whether a run's own listeners still hear a request (issue 7574). A closed port is free again and another test can take it at once, so what answers on a
/// port number says nothing about this run. Each probe is found only in the records of the listener that the run started. A connection that stays open with no
/// answer fails the probe, which is how a socket that was left open shows.
/// </summary>
internal static class WorkshopListenerProbe
{
    public static async Task<bool> FrontDoorHears(WorkshopProxyHandle run, CancellationToken ct)
    {
        var path = "/probe-" + RealTime.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(run.FrontDoorUrl + path));
        request.Headers.Add("Cookie", $"__sindri_workshop={run.Token}");
        return await Send(request, ct) && await Recorded(() => run.TrafficSnapshot().Any(entry => string.Equals(entry.Path, path, StringComparison.Ordinal)), ct);
    }

    public static async Task<bool> PostHogHears(WorkshopProxyHandle run, CancellationToken ct)
    {
        var name = "probe-" + RealTime.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(run.PostHogUrl + "/capture"))
        {
            Content = new StringContent($$"""{"event":"{{name}}"}""", Encoding.UTF8, "application/json"),
        };
        return await Send(request, ct) && await Recorded(() => run.PostHogEventsSnapshot().Contains(name, StringComparer.Ordinal), ct);
    }

    public static async Task<bool> OtelHears(WorkshopOtelHandle run, CancellationToken ct)
    {
        var name = "probe-" + RealTime.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(run.Endpoint + "/v1/traces"))
        {
            Content = new StringContent(
                $$"""{"resourceSpans":[{"scopeSpans":[{"spans":[{"traceId":"0af7651916cd43dd8448eb211c80319c","spanId":"b7ad6b7169203331","name":"{{name}}","startTimeUnixNano":"1","endTimeUnixNano":"2"}]}]}]}""",
                Encoding.UTF8,
                "application/json"),
        };
        request.Headers.Add("Authorization", "Bearer " + run.Token);
        return await Send(request, ct) && await Recorded(() => run.Correlator.SnapshotSpans().Any(span => string.Equals(span.Name, name, StringComparison.Ordinal)), ct);
    }

    // The front door writes its record after it wrote the answer, so the caller can have the answer first.
    private static async Task<bool> Recorded(Func<bool> seen, CancellationToken ct)
    {
        var waited = Stopwatch.StartNew();
        while (!seen() && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10, ct);
        }

        return seen();
    }

    private static async Task<bool> Send(HttpRequestMessage request, CancellationToken ct)
    {
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(10) };
        try
        {
            using var response = await client.SendAsync(request, ct);
            return true;
        }
        catch (HttpRequestException)
        {
            return false;   // refused, or closed by whoever holds the port now
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;   // whoever holds the port now never answered
        }
    }

    /// <summary>Takes a port that a run just gave back, as another test can, and hangs up on whoever connects.</summary>
    internal sealed class Stranger : IDisposable
    {
        private readonly TcpListener _listener;

        public Stranger(int port)
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            try
            {
                _listener.Start();
            }
            catch (SocketException)
            {
                return;   // another test took it first, which is the same order
            }

            _ = HangUp();
        }

        public void Dispose() => _listener.Dispose();

        private async Task HangUp()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync(CancellationToken.None);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                // the listener was disposed
            }
        }
    }

    /// <summary>The real proxy, keeping the handle it gave the run.</summary>
    internal sealed class KeptProxy(IWorkshopProxy inner) : IWorkshopProxy
    {
        public WorkshopProxyHandle? Handle { get; private set; }

        public async ValueTask<WorkshopProxyHandle> Start(WorkshopProxyOptions options, CancellationToken cancellationToken) =>
            Handle = await inner.Start(options, cancellationToken);
    }

    /// <summary>The real receiver, keeping the handle it gave the run.</summary>
    internal sealed class KeptOtel(IWorkshopOtelReceiver inner) : IWorkshopOtelReceiver
    {
        public WorkshopOtelHandle? Handle { get; private set; }

        public async ValueTask<Result<WorkshopOtelHandle>> Start(CancellationToken cancellationToken)
        {
            var started = await inner.Start(cancellationToken);
            Handle = started.IsSuccess ? started.Value : null;
            return started;
        }
    }
}
