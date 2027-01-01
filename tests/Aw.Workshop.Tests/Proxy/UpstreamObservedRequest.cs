namespace Aw.Workshop.Tests.Proxy;

internal sealed record UpstreamObservedRequest(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string> Headers,
    string Body);
