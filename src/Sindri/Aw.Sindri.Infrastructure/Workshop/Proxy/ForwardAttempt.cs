namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed record ForwardAttempt(
    HttpRequestHead Head,
    byte[] Body,
    long StartedTimestamp,
    string Traceparent);
