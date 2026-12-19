using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>
/// The HTTP calls through the forward, on loopback: <c>GET /app/ready</c>, <c>POST /app/pair</c> (header <c>X-Sindri-Remote: 1</c>, no Origin) and
/// <c>GET /sindri/ping</c> with <c>X-Sindri-Token</c>. An adapter follows no redirect, reads at most 64 KB and maps 401 to <see cref="CheckKind.Lost"/> only.
/// </summary>
public interface ILinkHttp
{
    /// <summary>Asks who answers on the forwarded port. No secret goes in this request.</summary>
    /// <param name="localPort">The forwarded port.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The answer.</returns>
    public ValueTask<ReachedAnswer> Reached(int localPort, CancellationToken cancellationToken);

    /// <summary>Exchanges a pair code for a credential.</summary>
    /// <param name="localPort">The forwarded port.</param>
    /// <param name="code">The pair code.</param>
    /// <param name="deviceName">The name this phone shows on the computer.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The device and its credential, or the refusal.</returns>
    public ValueTask<Result<PairedDevice>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken);

    /// <summary>Asks the computer's Sindri who it is, with the credential.</summary>
    /// <param name="localPort">The forwarded port.</param>
    /// <param name="credential">The credential.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The answer.</returns>
    public ValueTask<CheckAnswer> Check(int localPort, DeviceCredential credential, CancellationToken cancellationToken);
}
