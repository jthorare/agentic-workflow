namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Tells a host that only answers on the person's own network: a .local name or a private or link-local address.</summary>
internal static class PrivateHost
{
    /// <summary>Whether the host is such a one.</summary>
    /// <param name="host">The host name or address.</param>
    /// <returns>True for a .local name, 10/8, 172.16/12, 192.168/16, 169.254/16, fc00::/7 and fe80::/10.</returns>
    internal static bool Is(string host) => throw new NotSupportedException();
}
