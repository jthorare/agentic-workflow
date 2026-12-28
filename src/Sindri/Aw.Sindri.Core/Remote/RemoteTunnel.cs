using System.Globalization;

namespace Aw.Sindri.Core.Remote;

/// <summary>The two lines a person needs to reach the remote port from another machine (issue 5561): the ssh command and the address to open.</summary>
public static class RemoteTunnel
{
    /// <summary>The ssh command that forwards the same port number on the other machine to the remote port here.</summary>
    /// <param name="port">The remote port.</param>
    /// <param name="sshTarget">'user@host' of this machine.</param>
    /// <returns>'ssh -N -L 7411:127.0.0.1:7411 user@host'.</returns>
    public static string Command(int port, string sshTarget) =>
        string.Create(CultureInfo.InvariantCulture, $"ssh -N -L {port}:127.0.0.1:{port} {sshTarget}");

    /// <summary>The address to open on the other machine once the tunnel is up.</summary>
    /// <param name="port">The forwarded port.</param>
    /// <returns>'http://127.0.0.1:7411/app'.</returns>
    public static string Url(int port) => string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}/app");
}
