using System.Net.Sockets;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Host.Executor;

/// <summary>Doctor's 'executor' row: none while the layer is off; turned on, ok when serve's broker answers on its socket.</summary>
internal sealed class ExecutorDoctorChecks(ExecutorSettings settings) : IDoctorChecks
{
    private const string Name = "executor";

    public async ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken)
    {
        if (!settings.Enabled)
        {
            return [];
        }

        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(settings.SocketPath), cancellationToken).ConfigureAwait(false);
            return [new DoctorCheck(Name, CheckState.Ok, "listening for the registered 'executor' MCP server", Fix: null)];
        }
        catch (Exception e) when (e is SocketException or ArgumentException)
        {
            return [new DoctorCheck(Name, CheckState.Warn, "turned on, but Sindri is not serving it (Sindri is down, started before it was turned on, or port 4312 is taken)",
                "sindri restart; to turn it off: scripts/install-executor.sh --uninstall")];
        }
    }
}
