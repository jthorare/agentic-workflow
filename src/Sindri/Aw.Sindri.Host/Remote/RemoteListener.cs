using System.Net.Sockets;
using System.Globalization;
using System.Net;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The remote port of this process (boards PR 13, issue 5561): a second Kestrel listener on 127.0.0.1 only, bound and unbound while serve runs through
/// <see cref="RemoteEndpointSource"/>. Nothing here listens on another interface: a phone or laptop reaches the port through an ssh tunnel.
/// </summary>
/// <param name="source">The endpoint Kestrel watches.</param>
/// <param name="services">The container: the web server is resolved from it when a call needs it, so a host without one (the CLI's) still composes.</param>
/// <param name="clock">Paces the wait for the bind.</param>
/// <param name="port">The remote port (AW_SINDRI_REMOTE_PORT, default 7411).</param>
/// <param name="sshTarget">How another machine names this host over ssh (AW_SINDRI_REMOTE_HOST); null or blank means this user at this host name.</param>
internal sealed class RemoteListener(RemoteEndpointSource source, IServiceProvider services, TimeProvider clock, int port, string? sshTarget = null) : IRemoteListener, IDisposable
{
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(6);   // Kestrel gives its open connections 5 seconds when an endpoint stops
    private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(25);

    private readonly SemaphoreSlim _gate = new(1, 1);

    public int Port => port;

    public bool Listening => Addresses()?.Contains(Url) == true;

    /// <summary>The environment variable that names this host as another machine reaches it over ssh ('me@box.local', an ssh config alias).</summary>
    internal const string TargetVariable = "AW_SINDRI_REMOTE_HOST";

    public string SshTarget { get; } = string.IsNullOrWhiteSpace(sshTarget) ? Environment.UserName + "@" + Dns.GetHostName() : sshTarget.Trim();

    private string Url { get; } = string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}");

    public void Dispose() => _gate.Dispose();

    public string? ClosedReason { get; private set; }

    public async ValueTask<Result<Unit>> Open(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var opened = await OpenLocked(cancellationToken).ConfigureAwait(false);
            ClosedReason = opened.IsError ? opened.Error.Message : null;
            return opened;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<Result<Unit>> OpenLocked(CancellationToken cancellationToken)
    {
        if (Addresses() is not { } addresses)
        {
            return SindriErrors.RemoteOff.With("This process has no web listener, so it can't open the remote port (fix: run 'sindri remote on' against the running control plane)");
        }

        if (addresses.Contains(Url))
        {
            return Unit.Value;
        }

        if (Refusal(addresses) is { } refusal)
        {
            return SindriErrors.RemoteOff.With("Remote access can't turn on: " + refusal);
        }

        if (Started() && Taken())
        {
            return SindriErrors.RemoteOff.With(string.Create(CultureInfo.InvariantCulture,
                $"another program holds 127.0.0.1:{port} (fix: close that program, or set {RemotePorts.Variable} to another port, then run 'sindri restart')"));
        }

        source.Set(Url);
        if (!Started() || await Until(listening: true, cancellationToken).ConfigureAwait(false))
        {
            return Unit.Value;   // before the server starts, Kestrel binds the endpoint with its own listener
        }

        source.Set(url: null);
        return SindriErrors.RemoteOff.With(string.Create(CultureInfo.InvariantCulture,
            $"127.0.0.1:{port} didn't open within {_wait.TotalSeconds:0} seconds (fix: sindri restart; when it stays closed, set {RemotePorts.Variable} to another port)"));
    }

    // why: asked before Kestrel is told to bind, so a port another program holds is an answer at once and never a failed bind in the server's log
    private bool Taken()
    {
        try
        {
            using var probe = new TcpListener(IPAddress.Loopback, port);
            probe.Start();
            probe.Stop();
            return false;
        }
        catch (SocketException)
        {
            return true;
        }
    }

    public async ValueTask<Result<Unit>> Close(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (source.Url is null && !Listening)
            {
                return Unit.Value;
            }

            source.Set(url: null);
            ClosedReason = null;
            return !Started() || await Until(listening: false, cancellationToken).ConfigureAwait(false)
                ? Unit.Value
                : SindriErrors.RemoteOff.With(string.Create(CultureInfo.InvariantCulture,
                    $"127.0.0.1:{port} is still open after {_wait.TotalSeconds:0} seconds; remote requests are refused all the same (fix: sindri restart closes the port)"));
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    private async ValueTask<bool> Until(bool listening, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + _wait;
        while (Listening != listening)
        {
            if (clock.GetUtcNow() >= deadline)
            {
                return false;
            }

            await Task.Delay(_step, clock, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private bool Started() => services.GetService<IHostApplicationLifetime>()?.ApplicationStarted.IsCancellationRequested == true;

    private ICollection<string>? Addresses() => services.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses;

    // why: a port another listener of this process holds is Sindri's own port, where every local caller class lives; 80 and 443 are the ports a sandbox's proxy dials
    private string? Refusal(ICollection<string> addresses)
    {
        foreach (var address in addresses.ToArray())
        {
            if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && RemotePorts.Refusal(port, uri.Port) is { } taken)
            {
                return taken;
            }
        }

        return RemotePorts.Refusal(port, sindriPort: -1);
    }
}
