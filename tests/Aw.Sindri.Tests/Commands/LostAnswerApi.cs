namespace Aw.Sindri.Tests.Commands;

/// <summary>An API that takes a POST and goes away before it answers, so the caller can't tell whether the write was made.</summary>
internal sealed class LostAnswerApi : HttpMessageHandler
{
    /// <summary>The body of the last request, or null before one.</summary>
    public string? Body { get; private set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException("the connection was closed");
    }
}
