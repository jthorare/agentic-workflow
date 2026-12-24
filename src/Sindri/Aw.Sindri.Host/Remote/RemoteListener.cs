using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Remote;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// The remote port of this process (boards PR 13, issue 5561): a second Kestrel listener on 127.0.0.1 only, bound and unbound while serve runs through
/// <see cref="RemoteEndpointSource"/>. Nothing here listens on another interface: a phone or laptop reaches the port through an ssh tunnel.
/// A client never assumes the number: it reads the port from 'sindri remote status --json' on every connect. So when nobody named a port and the default
/// one is taken, by a look before the bind or by a bind that failed, the system picks a free loopback port and <see cref="Port"/> reports that one.
/// A port a person named stays closed when it is taken, with the reason.
/// </summary>
/// <param name="source">The endpoint Kestrel watches.</param>
/// <param name="services">The container: the web server is resolved from it when a call needs it, so a host without one (the CLI's) still composes.</param>
/// <param name="clock">Paces the wait for the bind.</param>
/// <param name="options">The port to try, whether a person named it, the ssh name of this host and the port file.</param>
internal sealed class RemoteListener(RemoteEndpointSource source, IServiceProvider services, TimeProvider clock, RemoteListenerOptions options) : IRemoteListener, IDisposable
{
    /// <summary>The environment variable that names this host as another machine reaches it over ssh ('me@box.local', an ssh config alias).</summary>
    internal const string TargetVariable = "AW_SINDRI_REMOTE_HOST";

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(6);   // Kestrel gives its open connections 5 seconds when an endpoint stops
    // why: a person who lost a phone waits for this, and an 'on' that holds the command gate may wait behind it
    private static readonly TimeSpan _grace = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(25);
    // why: Kestrel binds a config change in milliseconds and tells nobody when the bind is refused (#6234); after this long an unlisted, held port is another program's
    private static readonly TimeSpan _refused = TimeSpan.FromMilliseconds(500);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile int _port = options.Port;

    public int Port => _port;

    public bool Listening => Addresses()?.Contains(Url) == true;

    public string SshTarget { get; } = string.IsNullOrWhiteSpace(options.SshTarget) ? Environment.UserName + "@" + Dns.GetHostName() : options.SshTarget.Trim();

    public string? ClosedReason { get; private set; }

    private string Url => string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{_port}");

    public void Dispose() => _gate.Dispose();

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

    public async ValueTask<Result<Unit>> Close(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ClosedReason = null;
            if (source.Url is null && !Listening)
            {
                return Unit.Value;
            }

            source.Set(url: null);
            Record(port: null);
            var closed = !Started() || await Until(listening: false, _grace, cancellationToken).ConfigureAwait(false) || await CutOff(cancellationToken).ConfigureAwait(false);
            var was = _port;
            _port = options.Port;   // the next 'on' tries the first port again
            return closed
                ? Unit.Value
                : SindriErrors.RemoteOff.With(string.Create(CultureInfo.InvariantCulture,
                    $"127.0.0.1:{was} is still open after {_wait.TotalSeconds:0} seconds; remote requests are refused all the same (fix: sindri restart closes the port)"));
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

        if (source.Url == Url && addresses.Contains(Url))   // an address Kestrel was told to close can still be listed
        {
            return Unit.Value;
        }

        var chosen = Choose(addresses);
        if (chosen.IsError)
        {
            return chosen;
        }

        if (await Bind(cancellationToken).ConfigureAwait(false))
        {
            return Unit.Value;
        }

        if (!options.Named)
        {
            _port = Free();   // another program took the port between the look and the bind
            if (await Bind(cancellationToken).ConfigureAwait(false))
            {
                return Unit.Value;
            }
        }

        return SindriErrors.RemoteOff.With(string.Create(CultureInfo.InvariantCulture,
            $"127.0.0.1:{_port} didn't open within {_wait.TotalSeconds:0} seconds: another program may hold it (fix: sindri restart; when it stays closed, set {RemotePorts.Variable} to another port)"));
    }

    // Settles which port to bind: the named or default one, or a free one when nobody named a port and the default can't be used.
    private Result<Unit> Choose(ICollection<string> addresses)
    {
        var refusal = Refusal(addresses);
        if (refusal is null && !(Started() && (options.Taken ?? Taken)(_port)))
        {
            return Unit.Value;
        }

        if (!options.Named)
        {
            _port = Free();   // nobody named a port, so any free one serves: a client reads the number from 'sindri remote status --json'
            return Unit.Value;
        }

        return SindriErrors.RemoteOff.With(refusal is not null
            ? "Remote access can't turn on: " + refusal
            : string.Create(CultureInfo.InvariantCulture,
                $"another program holds 127.0.0.1:{_port} (fix: close that program, or set {RemotePorts.Variable} to another port, then run 'sindri restart')"));
    }

    private async ValueTask<bool> Bind(CancellationToken cancellationToken)
    {
        source.Set(Url);
        if (!Started() || await Appears(cancellationToken).ConfigureAwait(false))
        {
            Record(_port);
            return true;   // before the server starts, Kestrel binds the endpoint with its own listener
        }

        source.Set(url: null);
        return false;
    }

    // Waits for Kestrel to list the address: only that says the listener is ours, since any program that holds the port answers a connection too.
    // A port that is still unlisted and held after a moment was refused, so the rest of the wait is not spent on it. It is looked at once: the look binds the port for an instant.
    private async ValueTask<bool> Appears(CancellationToken cancellationToken)
    {
        if (await Until(listening: true, _refused, cancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        if (Taken(_port) && !Listening)
        {
            return false;
        }

        return await Until(listening: true, _wait - _refused, cancellationToken).ConfigureAwait(false);
    }

    // why: 'sindri doctor' runs in another process and probes the port that is open, which may not be the default one
    private void Record(int? port)
    {
        if (options.PortFile is not { } file)
        {
            return;
        }

        try
        {
            if (port is { } open)
            {
                File.WriteAllText(file, open.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                File.Delete(file);
            }
        }
        catch (IOException)
        {
            // doctor then probes the first port
        }
        catch (UnauthorizedAccessException)
        {
            // the same
        }
    }

    // why: asked before Kestrel is told to bind, so a port another program holds is an answer at once and never a failed bind in the server's log
    private static bool Taken(int port)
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

    private static int Free()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    // Kestrel stopped listening at once and waits for its connections; one that didn't end by itself is cut.
    private ValueTask<bool> CutOff(CancellationToken cancellationToken)
    {
        source.Cut();
        return Until(listening: false, _wait, cancellationToken);
    }

    private async ValueTask<bool> Until(bool listening, TimeSpan limit, CancellationToken cancellationToken)
    {
        var deadline = clock.GetUtcNow() + limit;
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
            if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && RemotePorts.Refusal(_port, uri.Port) is { } taken)
            {
                return taken;
            }
        }

        return RemotePorts.Refusal(_port, sindriPort: -1);
    }
}
