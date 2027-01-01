using Aw.Sindri.Core.Secrets;

namespace Aw.Sindri.Infrastructure.Secrets;

/// <summary>The two connection pools of the clients that send a stored token. A 401 on either drops the remembered keychain answers (<see cref="TokenRefusalHandler"/>).</summary>
/// <param name="secrets">The resolver that remembers.</param>
internal sealed class TokenHttp(ISecretPointers secrets) : IDisposable
{
    private readonly TokenRefusalHandler _following = new(secrets, new SocketsHttpHandler());
    private readonly TokenRefusalHandler _direct = new(secrets, new SocketsHttpHandler { AllowAutoRedirect = false });

    /// <summary>Gets the handler that never follows a redirect.</summary>
    internal HttpMessageHandler Direct => _direct;

    /// <summary>Makes a client that never follows a redirect on its own: a poller refuses one that leaves the preset's host.</summary>
    /// <returns>The client; the pool outlives it.</returns>
    internal HttpClient DirectClient() => new(_direct, disposeHandler: false);

    /// <summary>Makes a client that follows redirects.</summary>
    /// <returns>The client; the pool outlives it.</returns>
    internal HttpClient FollowingClient() => new(_following, disposeHandler: false);

    /// <inheritdoc />
    public void Dispose()
    {
        _following.Dispose();
        _direct.Dispose();
    }
}
