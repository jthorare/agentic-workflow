namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /app/pair.</summary>
/// <param name="Code">The pair code as typed or scanned.</param>
/// <param name="Name">What the person calls the device, or null.</param>
/// <param name="Transport">Ignored: every client gets the credential in the answer and keeps it itself. Accepted so a body that still names it parses.</param>
internal sealed record PairDeviceBody(string? Code, string? Name = null, string? Transport = null);
