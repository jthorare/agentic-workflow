using System.Globalization;
using System.Net.Sockets;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed class ProxyForwarder(ProxyForwarderContext context)
{
    private static readonly SimpleHttpResponse _badGateway = new(502, "Bad Gateway", "Upstream workshop server is unreachable");
    private static readonly SimpleHttpResponse _dropped = new(503, "Service Unavailable", "Request dropped by workshop request gate");
    private static readonly KeyValuePair<string, string>[] _droppedHeaders = [new("X-Sindri-Chaos", "dropped")];
    private readonly string _upstreamAuthority = string.Create(CultureInfo.InvariantCulture, $"{context.UpstreamHost}:{context.UpstreamPort}");

    internal async ValueTask<bool> ForwardHttpAsync(BufferedSocketStream client, HttpRequestHead head, byte[] body, CancellationToken cancellationToken)
    {
        var traceparent = TraceparentCodec.ResolveOrCreate(head.FirstHeader("traceparent"));
        var attempt = new ForwardAttempt(head, body, context.Clock.GetTimestamp(), traceparent);
        var decision = await EvaluateGateAsync(head, traceparent, cancellationToken).ConfigureAwait(false);
        if (decision.Action == WorkshopRequestGateAction.Drop)
        {
            await HttpWire.WriteSimpleResponseAsync(client.Inner, _dropped, _droppedHeaders, cancellationToken).ConfigureAwait(false);
            RecordIfIncluded(head, status: 503, attempt.StartedTimestamp, traceparent);
            return false;
        }

        await ApplyGateDelayAsync(decision, cancellationToken).ConfigureAwait(false);
        await DispatchDuplicatesAsync(decision, attempt, cancellationToken).ConfigureAwait(false);
        return await ForwardPrimaryHttpAsync(client, attempt, cancellationToken).ConfigureAwait(false);
    }

    internal async ValueTask ForwardWebSocketAsync(BufferedSocketStream client, HttpRequestHead head, CancellationToken cancellationToken)
    {
        var attempt = new ForwardAttempt(head, [], context.Clock.GetTimestamp(), TraceparentCodec.ResolveOrCreate(head.FirstHeader("traceparent")));
        using var upstream = new TcpClient();
        var socketId = context.Sockets.TrackSocket(upstream);
        if (socketId == 0)
        {
            return;
        }

        try
        {
            if (!await TryConnectAsync(upstream, cancellationToken).ConfigureAwait(false))
            {
                await HttpWire.WriteSimpleResponseAsync(client.Inner, _badGateway, extraHeaders: null, cancellationToken).ConfigureAwait(false);
                RecordIfIncluded(head, status: 502, attempt.StartedTimestamp, attempt.Traceparent);
                return;
            }

            await RelayWebSocketHandshakeAsync(client, new BufferedSocketStream(upstream.GetStream()), attempt, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            context.Sockets.ReleaseSocket(socketId);
        }
    }

    private async ValueTask RelayWebSocketHandshakeAsync(BufferedSocketStream client, BufferedSocketStream upstream, ForwardAttempt attempt, CancellationToken cancellationToken)
    {
        var headers = ProxyHeaderRewrite.BuildUpstreamHeaders(_upstreamAuthority, attempt.Head, attempt.Traceparent, isWebSocket: true, bodyLength: null);
        await HttpWire.WriteHeadersBlockAsync(upstream.Inner, $"{attempt.Head.Method} {attempt.Head.Target} HTTP/1.1", headers, cancellationToken).ConfigureAwait(false);
        await upstream.Inner.FlushAsync(cancellationToken).ConfigureAwait(false);

        var responseHead = await HttpWire.ReadResponseHeadAsync(upstream, cancellationToken).ConfigureAwait(false);
        await HttpWire.WriteHeadersBlockAsync(client.Inner, responseHead.StatusLine, responseHead.Headers, cancellationToken).ConfigureAwait(false);
        await client.Inner.FlushAsync(cancellationToken).ConfigureAwait(false);
        RecordIfIncluded(attempt.Head, responseHead.StatusCode, attempt.StartedTimestamp, attempt.Traceparent);

        if (responseHead.StatusCode == 101)
        {
            await WebSocketTunnel.RelayAsync(client, upstream, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            _ = await HttpWire.StreamResponseBodyAsync(upstream, client.Inner, responseHead, attempt.Head.Method, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<bool> ForwardPrimaryHttpAsync(BufferedSocketStream client, ForwardAttempt attempt, CancellationToken cancellationToken)
    {
        using var upstream = new TcpClient();
        var socketId = context.Sockets.TrackSocket(upstream);
        if (socketId == 0)
        {
            return false;
        }

        try
        {
            if (!await TryConnectAsync(upstream, cancellationToken).ConfigureAwait(false))
            {
                await HttpWire.WriteSimpleResponseAsync(client.Inner, _badGateway, extraHeaders: null, cancellationToken).ConfigureAwait(false);
                RecordIfIncluded(attempt.Head, status: 502, attempt.StartedTimestamp, attempt.Traceparent);
                return false;
            }

            return await ExchangeHttpAsync(client, new BufferedSocketStream(upstream.GetStream()), attempt, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            context.Sockets.ReleaseSocket(socketId);
        }
    }

    private async ValueTask<bool> ExchangeHttpAsync(BufferedSocketStream client, BufferedSocketStream upstream, ForwardAttempt attempt, CancellationToken cancellationToken)
    {
        await SendHttpRequestAsync(upstream.Inner, attempt, cancellationToken).ConfigureAwait(false);
        var responseHead = await HttpWire.ReadResponseHeadAsync(upstream, cancellationToken).ConfigureAwait(false);
        var clientHeaders = ProxyHeaderRewrite.FilterClientResponseHeaders(responseHead);
        await HttpWire.WriteHeadersBlockAsync(client.Inner, responseHead.StatusLine, clientHeaders, cancellationToken).ConfigureAwait(false);
        await client.Inner.FlushAsync(cancellationToken).ConfigureAwait(false);

        var keepAlive = await HttpWire.StreamResponseBodyAsync(upstream, client.Inner, responseHead, attempt.Head.Method, cancellationToken).ConfigureAwait(false);
        RecordIfIncluded(attempt.Head, responseHead.StatusCode, attempt.StartedTimestamp, attempt.Traceparent);
        return keepAlive && !attempt.Head.WantsClose();
    }

    private async ValueTask DispatchDuplicatesAsync(WorkshopGateDecision decision, ForwardAttempt attempt, CancellationToken cancellationToken)
    {
        if (decision.Action != WorkshopRequestGateAction.Duplicate)
        {
            return;
        }

        var extra = Math.Max(1, decision.DuplicateCount - 1);
        for (var i = 0; i < extra; i++)
        {
            await DispatchDiscardAsync(attempt, cancellationToken).ConfigureAwait(false);
            if (decision.Delay > TimeSpan.Zero)
            {
                await Task.Delay(decision.Delay, context.Clock, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask DispatchDiscardAsync(ForwardAttempt attempt, CancellationToken cancellationToken)
    {
        using var upstream = new TcpClient();
        var socketId = context.Sockets.TrackSocket(upstream);
        if (socketId == 0)
        {
            return;
        }

        try
        {
            if (!await TryConnectAsync(upstream, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            var stream = new BufferedSocketStream(upstream.GetStream());
            await SendHttpRequestAsync(stream.Inner, attempt, cancellationToken).ConfigureAwait(false);
            _ = await HttpWire.ReadResponseHeadAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidDataException)
        {
            _ = ex;
        }
        finally
        {
            context.Sockets.ReleaseSocket(socketId);
        }
    }

    private async ValueTask SendHttpRequestAsync(NetworkStream upstream, ForwardAttempt attempt, CancellationToken cancellationToken)
    {
        var hasBodyHeader = attempt.Head.FirstHeader("Content-Length") is not null
            || attempt.Head.FirstHeader("Transfer-Encoding") is not null;
        var bodyLen = attempt.Body.Length > 0 || hasBodyHeader ? attempt.Body.Length : (int?)null;
        var headers = ProxyHeaderRewrite.BuildUpstreamHeaders(_upstreamAuthority, attempt.Head, attempt.Traceparent, isWebSocket: false, bodyLen);
        await HttpWire.WriteHeadersBlockAsync(upstream, $"{attempt.Head.Method} {attempt.Head.Target} HTTP/1.1", headers, cancellationToken).ConfigureAwait(false);
        if (attempt.Body.Length > 0)
        {
            await upstream.WriteAsync(attempt.Body, cancellationToken).ConfigureAwait(false);
        }

        await upstream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<WorkshopGateDecision> EvaluateGateAsync(HttpRequestHead head, string traceparent, CancellationToken cancellationToken) =>
        context.RequestGate is null
            ? WorkshopGateDecision.Allow()
            : await context.RequestGate.Evaluate(new WorkshopGateRequest(head.Method, head.Target, traceparent), cancellationToken).ConfigureAwait(false);

    private async ValueTask ApplyGateDelayAsync(WorkshopGateDecision decision, CancellationToken cancellationToken)
    {
        if (decision.Action == WorkshopRequestGateAction.Delay && decision.Delay > TimeSpan.Zero)
        {
            await Task.Delay(decision.Delay, context.Clock, cancellationToken).ConfigureAwait(false);
        }
        else if (decision.Action == WorkshopRequestGateAction.HoldUntil && decision.HoldUntilUtc is { } until)
        {
            var wait = until - context.Clock.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, context.Clock, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<bool> TryConnectAsync(TcpClient upstream, CancellationToken cancellationToken)
    {
        try
        {
            await upstream.ConnectAsync(context.UpstreamHost, context.UpstreamPort, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            _ = ex;
            return false;
        }
    }

    private void RecordIfIncluded(HttpRequestHead head, int status, long startedTimestamp, string traceparent)
    {
        if (BundlerAssetFilter.IsExcluded(head.Target))
        {
            return;
        }

        var elapsedMs = (long)context.Clock.GetElapsedTime(startedTimestamp).TotalMilliseconds;
        context.Traffic.Record(new TrafficSample(head.Method, head.Target, status, elapsedMs, traceparent, context.Clock.GetUtcNow(), Uncovered: false));
    }
}
