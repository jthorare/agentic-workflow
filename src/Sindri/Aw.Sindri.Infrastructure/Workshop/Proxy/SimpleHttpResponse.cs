namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed record SimpleHttpResponse(
    int StatusCode,
    string Reason,
    string Body = "",
    string ContentType = "text/plain; charset=utf-8",
    bool CloseConnection = true);
