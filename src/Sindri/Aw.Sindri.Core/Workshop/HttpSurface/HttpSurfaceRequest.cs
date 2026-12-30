namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>One HTTP request or webhook payload executed through the non-web Workshop HTTP surface.</summary>
/// <param name="Method">HTTP method (for example GET, POST, PUT).</param>
/// <param name="Path">Relative request path starting with '/' (for example '/webhooks/order').</param>
/// <param name="Body">Optional UTF-8 request body.</param>
/// <param name="DuplicateCopies">Number of extra duplicate deliveries to send after the initial request; allowed on Owned targets only.</param>
/// <param name="Headers">Optional extra request headers.</param>
public sealed record HttpSurfaceRequest(
    string Method,
    string Path,
    string Body = "",
    int DuplicateCopies = 0,
    IReadOnlyDictionary<string, string>? Headers = null);
