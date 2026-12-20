namespace Aw.RemoteLink.Core;

/// <summary>
/// Gives the phone's key for a computer, making it on first use (the Secure Enclave on iOS). Each <see cref="ComputerId"/> has a key of its own. Two ids that share
/// one key would share one line on the computer, and removing one would leave the other's access.
/// </summary>
public interface ILinkKeys
{
    /// <summary>Gets the signer of the key this phone uses for a computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>The signer.</returns>
    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken);
}
