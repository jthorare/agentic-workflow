using System.Text.Json;
using Aw.Kernel.Json;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>
/// The bytes a head writes: the computers for a file, one computer's link for the keychain. Bytes it can't read give the safe start: the lock on, or no trusted
/// host key, so the phone asks about the fingerprint again.
/// </summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal static class PhoneStorage
#pragma warning restore MA0182
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(StorageJsonContext.Default);

    internal static byte[] Write(PhoneData data) => AwJson.Serialize(
        new PhoneRecord([.. data.Computers.Select(static c => Record(c))], data.LockOn, (int)data.LockAfter.TotalSeconds), _json);

    internal static PhoneData ReadPhone(ReadOnlySpan<byte> bytes) => AwJson.Deserialize<PhoneRecord>(bytes, _json).Match(
        static r => new PhoneData([.. r.Computers.Select(static c => Saved(c)).OfType<SavedComputer>()], r.LockOn, TimeSpan.FromSeconds(Math.Max(0, r.LockAfterSeconds))),
        static _ => PhoneData.New);

    internal static byte[] Write(StoredLink link) => AwJson.Serialize(
        new LinkRecord(link.Pin?.Type, link.Pin?.Sha256, link.Credential?.Value, link.Paired?.Install.Value, link.Paired?.Device.Value), _json);

    internal static StoredLink ReadLink(ReadOnlySpan<byte> bytes) => AwJson.Deserialize<LinkRecord>(bytes, _json).Match(static r => Link(r), static _ => StoredLink.Empty);

    private static ComputerRecord Record(SavedComputer saved) => new(
        saved.Computer.Id.Value,
        saved.Computer.Name,
        saved.Computer.Host,
        saved.Computer.User,
        saved.Computer.Port,
        saved.HasKey,
        saved.LastConnected,
        saved.KeyMayBeThere,
        saved.PasswordWentOut,
        saved.KeysElsewhere,
        saved.PinnedHost);

    // A computer that the form would refuse is left out: the link would refuse it as well.
    private static SavedComputer? Saved(ComputerRecord record) =>
        ComputerId.Create(record.Id).Bind(id => new Computer(id, record.Name, record.Host, record.User, record.Port).Check())
            .Match<SavedComputer?>(computer => new SavedComputer(computer, record.HasKey, record.LastConnected)
            {
                KeyMayBeThere = record.KeyMayBeThere || record.HasKey,
                PasswordWentOut = record.PasswordWentOut,
                // An empty list stays the one empty value, so a computer read back equals the one saved.
                KeysElsewhere = record.KeysElsewhere is { Count: > 0 } places ? places : [],
                PinnedHost = record.PinnedHost,
            }, static _ => null);

    private static StoredLink Link(LinkRecord record) => new(
        record is { PinType: { } type, PinSha256: { } sha256 } ? new HostKeyPin(type, sha256) : null,
        record.Credential is { } credential ? new DeviceCredential(credential) : null,
        record.Device is { } device && InstallId.Create(record.Install) is { IsSuccess: true } install ? new PairedInstall(install.Value, new DeviceId(device)) : null);
}
