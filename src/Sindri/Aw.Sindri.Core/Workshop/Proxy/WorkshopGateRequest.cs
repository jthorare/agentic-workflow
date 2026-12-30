namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>Summary of an authenticated request evaluated by <see cref="IWorkshopRequestGate"/>.</summary>
/// <param name="Method">HTTP method.</param>
/// <param name="Path">Request target path.</param>
/// <param name="Traceparent">W3C traceparent propagated with the request, if any.</param>
public sealed record WorkshopGateRequest(string Method, string Path, string? Traceparent);
