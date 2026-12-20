namespace Aw.Sindri.Core.Tunnel;

/// <summary>Loopback ports on this machine (tunnel design 5).</summary>
public interface ILocalPorts
{
    /// <summary>Whether nothing listens on 127.0.0.1:port.</summary>
    /// <param name="port">The port.</param>
    /// <returns>True when it is free.</returns>
    public bool IsFree(int port);

    /// <summary>A free loopback port.</summary>
    /// <returns>The port.</returns>
    public int Free();
}
