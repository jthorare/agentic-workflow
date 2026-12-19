namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /app/pair.</summary>
/// <param name="Code">The pair code as typed or scanned.</param>
/// <param name="Name">What the person calls the device, or null.</param>
/// <param name="Transport">"bearer" for a native client that keeps the credential itself; null or "cookie" for a page.</param>
internal sealed record PairDeviceBody(string? Code, string? Name = null, string? Transport = null);
