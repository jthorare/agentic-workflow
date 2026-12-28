using System.Globalization;

namespace Aw.Sindri.Core.Remote;

/// <summary>The remote port's number (boards PR 13): AW_SINDRI_REMOTE_PORT, else 7411. It is a second loopback listener, reached through 'ssh -L'.</summary>
public static class RemotePorts
{
    /// <summary>The environment variable that sets the port.</summary>
    public const string Variable = "AW_SINDRI_REMOTE_PORT";

    /// <summary>The default port, one above Sindri's own default.</summary>
    public const int Default = 7411;

    /// <summary>The remote port for this process.</summary>
    /// <param name="environment">The process environment.</param>
    /// <returns>The variable's value when it is a port number, else the default.</returns>
    public static int From(Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return int.TryParse(environment(Variable), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535 ? port : Default;
    }

    /// <summary>Whether a person named the remote port. A named port that is taken stays closed; the default one falls back to a free port.</summary>
    /// <param name="environment">Reads the variable.</param>
    /// <returns>True when <see cref="Variable"/> holds a port number.</returns>
    public static bool Named(Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return int.TryParse(environment(Variable), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535;
    }

    /// <summary>
    /// Why the remote listener can't use <paramref name="port"/>, or null when it can. It must differ from Sindri's own port, and it is never 80 or 443:
    /// those are the only ports the sandbox egress proxy dials, so no sandboxed process can ask the proxy for the remote port.
    /// </summary>
    /// <param name="port">The remote port.</param>
    /// <param name="sindriPort">Sindri's own port.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Refusal(int port, int sindriPort) =>
        port == sindriPort ? string.Create(CultureInfo.InvariantCulture, $"the remote port {port} is Sindri's own port (fix: set {Variable} to another port)")
        : port is 80 or 443 ? string.Create(CultureInfo.InvariantCulture, $"the remote port can't be {port}: the sandbox proxy dials 80 and 443 (fix: set {Variable} to another port)")
        : null;
}
