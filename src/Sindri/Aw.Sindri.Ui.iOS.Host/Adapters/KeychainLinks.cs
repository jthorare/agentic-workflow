using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Storage;
using Security;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>
/// The keychain: what a link stores for one computer, and this phone's key for it. Both stay on this phone (no backup, no iCloud) and open only while the phone
/// is unlocked. Removing a computer removes both. Every call here takes the calling thread, so the app reads through its KeptSecrets.
/// </summary>
internal sealed class KeychainLinks : ILinkSecrets, ILinkKeys
{
    private const string Service = "sindri-link";
    private readonly Lock _gate = new();

    /// <inheritdoc />
    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken) => ValueTask.FromResult(Read(computer));

    /// <inheritdoc />
    public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken)
    {
        Write(computer, stored);
        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken)
    {
        using var entry = Entry(computer);
        Removed(SecKeyChain.Remove(entry));
        using var key = KeyEntry(computer);
        Removed(SecKeyChain.Remove(key));
        return ValueTask.CompletedTask;
    }

#pragma warning disable CA2000 // why: the signer keeps the key's handle for as long as a link signs with it; it goes with the signer
    /// <inheritdoc />
    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken) => ValueTask.FromResult<IKeySigner>(Key(computer));

    private EnclaveKey Key(ComputerId computer)
    {
        lock (_gate)
        {
            using var query = KeyEntry(computer);
            var found = SecKeyChain.QueryAsConcreteType(query, out var status) as SecKey;
            return status is SecStatusCode.Success or SecStatusCode.ItemNotFound
                ? new EnclaveKey(found ?? EnclaveKey.Make(Tag(computer)))
                : throw Failed("read", status);
        }
    }
#pragma warning restore CA2000

    private void Write(ComputerId computer, StoredLink stored)
    {
        var bytes = PhoneStorage.Write(stored);
        try
        {
            lock (_gate)
            {
                using var query = Entry(computer);
                using var data = NSData.FromArray(bytes);
                using var change = new SecRecord { ValueData = data, Accessible = SecAccessible.WhenUnlockedThisDeviceOnly };
                var status = SecKeyChain.Update(query, change);
                if (status == SecStatusCode.ItemNotFound)
                {
                    using var entry = Entry(computer);
                    (entry.ValueData, entry.Accessible) = (data, SecAccessible.WhenUnlockedThisDeviceOnly);
                    status = SecKeyChain.Add(entry);
                }

                if (status != SecStatusCode.Success)
                {
                    throw Failed("saved", status);
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static StoredLink Read(ComputerId computer)
    {
        using var query = Entry(computer);
        using var found = SecKeyChain.QueryAsData(query, wantPersistentReference: false, out var status);
        if (status == SecStatusCode.Success && found is not null)
        {
            return PhoneStorage.ReadLink(found.ToArray());
        }

        // Any other answer is not "empty": that would ask about the fingerprint again as if the computer were new.
        return status == SecStatusCode.ItemNotFound ? StoredLink.Empty : throw Failed("read", status);
    }

    private static SecRecord Entry(ComputerId computer) => new(SecKind.GenericPassword) { Service = Service, Account = computer.Value };

    private static SecRecord KeyEntry(ComputerId computer) => new(SecKind.Key) { ApplicationTag = Tag(computer), KeyType = SecKeyType.ECSecPrimeRandom, KeyClass = SecKeyClass.Private };

    private static NSData Tag(ComputerId computer) => NSData.FromString($"{Service}.{computer.Value}");

    private static void Removed(SecStatusCode status)
    {
        if (status is not (SecStatusCode.Success or SecStatusCode.ItemNotFound))
        {
            throw Failed("removed", status);
        }
    }

    private static CryptographicException Failed(string verb, SecStatusCode status) => new($"the keychain entry wasn't {verb}: {status}");
}
