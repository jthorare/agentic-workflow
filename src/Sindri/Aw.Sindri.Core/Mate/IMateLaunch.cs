using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The Mate's launch (Boards PR 8): one at a time. <see cref="Mint"/> replaces the previous launch, so an old secret stops working at once. The secret lives in memory here and as a hash
/// on disk (the launch files' own store); a restart of the control plane forgets it, and the Mate is then started again with a new one (issue 5966).
/// </summary>
public interface IMateLaunch
{
    /// <summary>The current launch, or null when none was minted since this process started.</summary>
    public MateCredentials? Current { get; }

    /// <summary>Whether <paramref name="launch"/> is the current Mate launch.</summary>
    /// <param name="launch">The launch a call named.</param>
    /// <returns>True for the current one.</returns>
    public bool IsCurrent(LaunchId launch);

    /// <summary>Makes a new launch id and secret, stores the secret's hash and forgets the previous launch's.</summary>
    /// <returns>The new credentials, or an error when the hash could not be stored.</returns>
    public Result<MateCredentials> Mint();

    /// <summary>Forgets the current launch: its hash is deleted and the forwarder stops passing calls.</summary>
    public void Forget();
}
