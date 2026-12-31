namespace Aw.UiDriver.Avalonia;

/// <summary>One parsed HTTP/1.1 request read from a loopback TCP connection.</summary>
/// <param name="Method">The HTTP method (for example GET or POST).</param>
/// <param name="Path">The request target path without query or fragment.</param>
/// <param name="Headers">Case-insensitive request headers.</param>
/// <param name="Body">The request body bytes, or empty when none was sent.</param>
internal sealed record LoopbackRequest(string Method, string Path, IReadOnlyDictionary<string, string> Headers, byte[] Body);
