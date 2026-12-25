using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>A session's tmux host as a server that answered showed it, with that server process.</summary>
/// <param name="ServerPid">The tmux server's pid.</param>
/// <param name="ServerStartTicks">Its start ticks: a restarted server numbers its panes from %0 again, so only the same process may give a pane back.</param>
/// <param name="Host">The host.</param>
internal sealed record HeldPlace(int ServerPid, long ServerStartTicks, HostInfo Host)
{
    /// <summary>Whether it is still the place under <paramref name="server"/>; a pass that found no socket can't say otherwise.</summary>
    internal bool IsUnder(ProcessEntry server, string? socket) =>
        ServerPid == server.Pid && ServerStartTicks == server.StartTicks && (socket is null || string.Equals(socket, Host.Tmux?.Socket, StringComparison.Ordinal));
}
