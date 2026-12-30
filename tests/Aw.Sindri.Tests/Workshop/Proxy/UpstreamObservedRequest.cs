namespace Aw.Sindri.Tests.Workshop.Proxy;

internal sealed record UpstreamObservedRequest(
    string Method,
    string Path,
    IReadOnlyDictionary<string, string> Headers,
    string Body);
