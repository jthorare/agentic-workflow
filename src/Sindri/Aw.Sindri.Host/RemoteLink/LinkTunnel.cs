using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>The tunnel of 'sindri remote connect' on Aw.RemoteLink's <see cref="ComputerLink"/>, the same link the phone app keeps, over this machine's ssh program.</summary>
internal sealed class LinkTunnel(LinkPieces pieces, IRemoteHostStore store, ITunnelWatcher watcher, TimeProvider clock) : IHostTunnel
{
    /// <inheritdoc />
    public async ValueTask<Error?> Keep(RemoteHostEntry entry, SshResolved to, string deviceName, bool pair, CancellationToken cancellationToken)
    {
        var host = SshHost.Parse(entry.Host);
        if (host.IsError)
        {
            return host.Error;
        }

        var record = new HostRecord(store, host.Value, entry);
        var reporter = new HostReporter(record, watcher, clock);
        await reporter.Tell(TunnelPhase.Connecting).ConfigureAwait(false);
        var reporting = reporter.Run();
        try
        {
            var link = Link(record, to, deviceName, reporter);
            await using (link.ConfigureAwait(false))
            {
                var why = await new HostWatch(link, record, reporter, clock).UntilStopped(pair, cancellationToken).ConfigureAwait(false);
                _ = await link.Disconnect().ConfigureAwait(false);
                return why;
            }
        }
        catch (HostStoreException broken)
        {
            return broken.Error;
        }
        finally
        {
            reporter.Close();
            await reporting.ConfigureAwait(false);
            _ = store.Publish(host.Value, endpoint: null);
        }
    }

    internal static ComputerId IdOf(SshHost host) => ComputerId.Create(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(host.Value)))[..32]).Value;

    private ComputerLink Link(HostRecord record, SshResolved to, string deviceName, HostReporter reporter)
    {
        // ssh gets the name as the person gave it, so its config for that name applies. The login and the port are what ssh itself made of it.
        var name = record.Host.Value;
        var computer = new Computer(IdOf(record.Host), name, name[(name.LastIndexOf('@') + 1)..], to.User, to.Port);
        var ports = new LinkPorts(pieces.Transport, new HeardHttp(pieces.Http, reporter.News), new HostSecrets(record, clock), pieces.Keys, pieces.Answers);

        // A laptop can sleep for days, so a lost tunnel is tried until the person stops it.
        return new ComputerLink(computer, ports, new LinkEnvironment(reporter, clock, deviceName, ReconnectTries: int.MaxValue));
    }
}
