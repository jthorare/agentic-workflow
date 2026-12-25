namespace Aw.Sindri.Tests.Commands;

/// <summary>An API whose caller gives up while it waits: the request is taken, then <paramref name="caller"/> is cancelled.</summary>
internal sealed class CancelledApi(CancellationTokenSource caller) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await caller.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
        throw new OperationCanceledException(cancellationToken);
    }
}
