namespace Aw.UiDriver.Avalonia;

/// <summary>The parsed request line and headers of one HTTP/1.1 request from a loopback TCP connection.</summary>
/// <param name="Method">The HTTP method (for example GET or POST).</param>
/// <param name="Path">The request target path without query or fragment.</param>
/// <param name="Headers">Case-insensitive request headers.</param>
internal sealed record LoopbackRequest(string Method, string Path, Dictionary<string, string> Headers);
