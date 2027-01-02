using System.Text;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Cli.Adapters;

/// <summary>The two files 'wf switch' touches in Sindri's home. The server's LaunchFileStore reads and writes the same ones; ClientFilesParityTests holds the two together.</summary>
/// <param name="home">Sindri's state directory.</param>
internal sealed class LaunchMarkers(string home)
{
    /// <summary>Whether the launch is open: its secret's hash is there until the session ends.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>True while it is open.</returns>
    public bool IsOpen(LaunchId launch) => File.Exists(Path.Combine(home, "launch", "secrets", launch.Value + ".hash"));

    /// <summary>Asks the launch's session to continue on another agent after its turn.</summary>
    /// <param name="launch">The launch.</param>
    /// <returns>False when it isn't open.</returns>
    public bool RequestSwitch(LaunchId launch)
    {
        if (!IsOpen(launch))
        {
            return false;
        }

        var folder = Path.Combine(home, LaunchFiles.Directory);
        OwnerOnly.EnsureDirectory(folder);
        OwnerOnly.WriteAtomically(Path.Combine(folder, launch.Value + LaunchFiles.SwitchSuffix), Encoding.UTF8.GetBytes("switch"));
        return true;
    }
}
