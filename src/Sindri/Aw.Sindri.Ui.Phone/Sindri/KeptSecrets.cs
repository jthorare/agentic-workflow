using Aw.RemoteLink.Core;

namespace Aw.Sindri.Ui.Phone.Sindri;

/// <summary>
/// The phone's store, with the credential of each computer kept for the calls to its Sindri: a read of the keychain takes the thread it is called on, and a
/// page makes many calls. The link itself reads the store each time, so that a dial finds out that the phone refuses its key. A credential is kept in memory
/// only while the app is open in front of its owner. Every write, a removal and a refusal by the computer drop it.
/// </summary>
/// <param name="store">The store itself.</param>
internal sealed class KeptSecrets(ILinkSecrets store) : ILinkSecrets
{
    private readonly Lock _gate = new();
    private readonly Dictionary<ComputerId, Task<DeviceCredential?>> _kept = [];
    private bool _keeps = true;

    /// <summary>
    /// Gets or sets who is told that this phone's identity on a computer is written anew or removed: a pairing, another fingerprint, another install. What was read
    /// with the old one is void. Told before the store changes and again after it, on the caller's thread.
    /// </summary>
    internal Action<ComputerId>? Renewed { get; set; }

    /// <summary>Keeps what a store says; one that does already stays as it is, so that all its users share what is kept.</summary>
    /// <param name="store">The store.</param>
    /// <returns>The store that keeps.</returns>
    internal static KeptSecrets Over(ILinkSecrets store) => store as KeptSecrets ?? new KeptSecrets(store);

    /// <inheritdoc />
    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken) => store.Load(computer, cancellationToken);

    /// <summary>Gives a computer's credential for a call, kept or read off the caller's thread.</summary>
    /// <param name="computer">The computer.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>The credential, or null when this phone isn't paired with it.</returns>
    internal async ValueTask<DeviceCredential?> Credential(ComputerId computer, CancellationToken cancellationToken)
    {
        var read = Reading(computer);
        try
        {
            var credential = await read.WaitAsync(cancellationToken).ConfigureAwait(false);
            if (credential is null)
            {
                ForgetIfStill(computer, read);   // nothing worth keeping: pairing may write one any moment
            }

            return credential;
        }
        catch (Exception) when (read.IsFaulted)
        {
            ForgetIfStill(computer, read);   // a refused read is asked again by the next call
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken)
    {
        Renewed?.Invoke(computer);
        try
        {
            await store.Save(computer, stored, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Renewed?.Invoke(computer);
            Forget(computer);   // after the write: a read that began before it may hold the old entry
        }
    }

    /// <inheritdoc />
    public async ValueTask Remove(ComputerId computer, CancellationToken cancellationToken)
    {
        Renewed?.Invoke(computer);
        Forget(computer);
        try
        {
            await Task.Run(() => store.Remove(computer, cancellationToken).AsTask(), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Forget(computer);
        }
    }

    /// <summary>Drops what is kept for a computer: the next call reads the store.</summary>
    /// <param name="computer">The computer.</param>
    internal void Forget(ComputerId computer)
    {
        lock (_gate)
        {
            _ = _kept.Remove(computer);
        }
    }

    /// <summary>The app opened in front of its owner, or it left or locked: then everything is dropped and nothing is kept until it is open again.</summary>
    /// <param name="open">Whether it is open.</param>
    internal void Open(bool open)
    {
        lock (_gate)
        {
            _keeps = open;
            if (!open)
            {
                _kept.Clear();
            }
        }
    }

    // Calls that start together share one read.
    private Task<DeviceCredential?> Reading(ComputerId computer)
    {
        lock (_gate)
        {
            if (_kept.TryGetValue(computer, out var kept))
            {
                return kept;
            }

            var read = Task.Run(async () => (await store.Load(computer, CancellationToken.None).ConfigureAwait(false)).Credential, CancellationToken.None);
            if (_keeps)
            {
                _kept[computer] = read;
            }

            return read;
        }
    }

    private void ForgetIfStill(ComputerId computer, Task<DeviceCredential?> read)
    {
        lock (_gate)
        {
            if (_kept.TryGetValue(computer, out var kept) && ReferenceEquals(kept, read))
            {
                _ = _kept.Remove(computer);
            }
        }
    }
}
