namespace Aw.Sindri.Infrastructure.Tunnel;

/// <summary>The body of 'POST /app/pair' as a native client sends it.</summary>
/// <param name="Code">The pair code.</param>
/// <param name="Name">The device's name.</param>
/// <param name="Transport">"bearer": the reply carries the credential once, in its token member.</param>
internal sealed record PairBodyWire(string Code, string Name, string Transport);
