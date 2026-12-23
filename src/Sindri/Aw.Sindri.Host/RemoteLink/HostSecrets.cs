using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Core.Tunnel;

namespace Aw.Sindri.Host.RemoteLink;

/// <summary>What the link keeps for one host: the credential in the host's own token file, the rest in its entry.</summary>
internal sealed class HostSecrets(HostRecord record, TimeProvider clock) : ILinkSecrets
{
    public ValueTask<StoredLink> Load(ComputerId computer, CancellationToken cancellationToken)
    {
        var entry = record.Entry;
        var token = Sure(record.Store.Token(record.Host));
        var paired = entry.Install is { } install && InstallId.Create(install) is { IsSuccess: true } id ? new PairedInstall(id.Value, new DeviceId(entry.Device ?? string.Empty)) : null;
        var pin = Pin(entry.HostKey);

        // A key or an install that is written down and can't be read is not "never paired": that would trust whatever answers now.
        return ValueTask.FromResult((pin is null && entry.HostKey is not null) || (paired is null && entry.Install is not null)
            ? StoredLink.Unreadable
            : new StoredLink(pin, token is null ? null : new DeviceCredential(token.Value), paired));
    }

    public ValueTask Save(ComputerId computer, StoredLink stored, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stored);

        // The credential goes first: an entry that names an install without its credential only makes the next connect pair again.
        _ = Sure(record.Store.SaveToken(record.Host, stored.Credential is { } credential ? new DeviceToken(credential.Value) : null));
        _ = Sure(record.Change(entry => entry with
        {
            HostKey = stored.Pin is { } pin ? $"{pin.Type} {pin.Sha256}" : null,
            Install = stored.Paired?.Install.Value,
            Device = stored.Paired?.Device.Value,
            PairedAt = stored.Paired is null ? null : stored.Paired.Device.Value == entry.Device ? entry.PairedAt : clock.GetUtcNow(),
        }));
        return ValueTask.CompletedTask;
    }

    public ValueTask Remove(ComputerId computer, CancellationToken cancellationToken) => Save(computer, StoredLink.Empty, cancellationToken);

    private static HostKeyPin? Pin(string? text) => text?.Split(' ') is [var type, var hash] ? new HostKeyPin(type, hash) : null;

    // The link has no word for a disk that fails, so this ends its call, and the connect turns it back into the store's own error.
    private static T Sure<T>(Result<T> result) => result.IsError ? throw new HostStoreException(result.Error) : result.Value;
}
