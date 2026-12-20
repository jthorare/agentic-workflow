using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>What a keeper works through, besides the dialer.</summary>
/// <param name="Store">The hosts folder.</param>
/// <param name="Link">The host's listener through the tunnel.</param>
/// <param name="Watcher">Who is told each change.</param>
/// <param name="Processes">The recorded processes.</param>
/// <param name="Clock">The clock for every wait.</param>
internal sealed record KeeperPorts(IRemoteHostStore Store, ITunnelLink Link, ITunnelWatcher Watcher, ITunnelProcesses Processes, TimeProvider Clock);
