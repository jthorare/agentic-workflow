using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Port: executes one HTTP request against a Workshop HTTP surface target without spawning a WebView.</summary>
public interface IHttpSurfaceTransport
{
    /// <summary>Sends a single HTTP request to <paramref name="target"/> and returns the bounded reply.</summary>
    /// <param name="target">Target endpoint and trust metadata.</param>
    /// <param name="request">HTTP request payload.</param>
    /// <param name="cancellationToken">Cancels the HTTP request.</param>
    /// <returns>The HTTP reply or an error.</returns>
    public ValueTask<Result<HttpSurfaceReply>> Send(HttpSurfaceTarget target, HttpSurfaceRequest request, CancellationToken cancellationToken);
}
