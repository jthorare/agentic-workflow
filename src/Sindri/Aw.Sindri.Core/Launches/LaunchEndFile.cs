using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Launches;

/// <summary>The end a session wrap writes down when it ends its agent itself and can't tell the control plane: one word in a file of the launch folder.</summary>
public static class LaunchEndFile
{
    /// <summary>The end of a session whose lease ran out: no heartbeat was answered for <see cref="LaunchRules.Lease"/>.</summary>
    public const string Unsupervised = "unsupervised";

    /// <summary>The end file of a launch, in the launch folder of a home.</summary>
    /// <param name="sindriHome">Sindri's home.</param>
    /// <param name="launch">The launch.</param>
    /// <returns>The file.</returns>
    public static string PathFor(string sindriHome, LaunchId launch) => $"{sindriHome}/launch/ends/{launch.Value}";
}
