namespace Aw.Sindri.Host.Remote;

/// <summary>What the remote port's listener is told at start.</summary>
/// <param name="Port">The port to try first: AW_SINDRI_REMOTE_PORT, or the default.</param>
/// <param name="Named">Whether a person named the port (AW_SINDRI_REMOTE_PORT). A named port that is taken stays closed; the default one falls back to a free port.</param>
/// <param name="SshTarget">How another machine names this host over ssh (AW_SINDRI_REMOTE_HOST); null or blank means this user at this host name.</param>
/// <param name="PortFile">The file that holds the open port's number for 'sindri doctor' in another process; null writes none.</param>
/// <param name="Taken">Asks whether another program holds a loopback port; null asks the system. A test passes its own to stage a port taken after the look.</param>
internal sealed record RemoteListenerOptions(int Port, bool Named, string? SshTarget = null, string? PortFile = null, Func<int, bool>? Taken = null)
{
    /// <summary>The name of the port file under the Sindri home.</summary>
    internal const string PortFileName = "remote.port";

    /// <summary>Reads the open port a running serve wrote, or <paramref name="fallback"/> when there is none.</summary>
    /// <param name="portFile">The port file.</param>
    /// <param name="fallback">The port to answer without a readable file.</param>
    /// <returns>The port.</returns>
    internal static int Recorded(string portFile, int fallback)
    {
        try
        {
            return int.TryParse(File.ReadAllText(portFile).Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port) && port is >= 1 and <= 65535
                ? port
                : fallback;
        }
        catch (IOException)
        {
            return fallback;
        }
        catch (UnauthorizedAccessException)
        {
            return fallback;
        }
    }
}
