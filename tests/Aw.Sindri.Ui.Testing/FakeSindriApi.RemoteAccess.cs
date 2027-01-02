using System.Net;
using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The remote access calls of the fake: the read and both switches answer <see cref="RemoteAnswer"/>; each write is recorded.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<string> _remoteWrites = [];

    /// <summary>GET /sindri/remote's answer: a bare 404 (an older Sindri) until a test sets one, so the card stays off other pages' tests.</summary>
    public RouteAnswer RemoteAnswer { get; set; } = new(HttpStatusCode.NotFound, string.Empty);

    /// <summary>When set, a read waits for it.</summary>
    public TaskCompletionSource? RemoteGate { get; set; }

    /// <summary>The answer of a switch; null answers like <see cref="RemoteAnswer"/>.</summary>
    public RouteAnswer? RemoteWriteAnswer { get; set; }

    /// <summary>The answer of a removal.</summary>
    public RouteAnswer RemoteRevokeAnswer { get; set; } = new(HttpStatusCode.OK, """{"closed":1}""");

    /// <summary>The route of every write received, in order.</summary>
    public IReadOnlyList<string> RemoteWrites { get { lock (_gate) { return [.. _remoteWrites]; } } }

    public async Task<Result<RemoteStatusView>> RemoteStatus(Uri api, CancellationToken cancellationToken)
    {
        if (RemoteGate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(true);
        }

        return Answer<RemoteStatusView>(api, RemoteRoutes.Status, RemoteAnswer);
    }

    public Task<Result<RemoteStatusView>> SetRemote(Uri api, bool on, CancellationToken cancellationToken)
    {
        var route = on ? RemoteRoutes.On : RemoteRoutes.Off;
        lock (_gate)
        {
            _remoteWrites.Add(route);
        }

        return Task.FromResult(Answer<RemoteStatusView>(api, route, RemoteWriteAnswer ?? RemoteAnswer));
    }

    public Task<Result<RemoteRevokedView>> RevokeRemoteDevice(Uri api, string device, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _remoteWrites.Add(RemoteRoutes.Revoke(device));
        }

        return Task.FromResult(Answer<RemoteRevokedView>(api, RemoteRoutes.Revoke(device), RemoteRevokeAnswer));
    }
}
