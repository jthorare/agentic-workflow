namespace Aw.RemoteLink.Core;

/// <summary>Where the phone keeps what it learned about each computer (the iOS Keychain, a file or memory in tests). Never holds a password.</summary>
public interface ILinkSecrets
{
    /// <summary>Reads what is stored for a computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>What is stored, or <see cref="StoredLink.Empty"/>.</returns>
    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken);

    /// <summary>Replaces what is stored for a computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <param name="stored">The new content.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>A task that completes when it is written.</returns>
    public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken);

    /// <summary>Forgets everything stored for a computer.</summary>
    /// <param name="computer">The computer.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>A task that completes when it is gone.</returns>
    public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken);
}
