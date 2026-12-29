using System.Globalization;
using System.Text.Json;
using Aw.Kernel.Json;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>
/// The bytes a head writes: the computers for a file, one computer's link for the keychain. Bytes it can't read are never taken for a new phone or a new computer: the
/// file is kept aside and the app says so, and a link reads as <see cref="StoredLink.Unreadable"/>.
/// </summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal static class PhoneStorage
#pragma warning restore MA0182
{
    private const int Version = 1;
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(StorageJsonContext.Default);

    internal static byte[] Write(PhoneData data) => AwJson.Serialize(
        new PhoneRecord([.. data.Computers.Select(static c => Record(c))], data.LockOn, (int)data.LockAfter.TotalSeconds, data.SetAside, Version, data.Removed), _json);

    // Whole is false when the bytes, or one computer in them, couldn't be read.
    internal static (PhoneData? Data, bool Whole) ReadPhone(ReadOnlySpan<byte> bytes) => AwJson.Deserialize<PhoneRecord>(bytes, _json).Match(
        static r => r.Version > Version ? (null, false) : Read(r),
        static _ => (null, false));

    /// <summary>
    /// Reads the phone's file. No file is a first start. A file that can't be read whole is moved aside under a dated name and kept, so the next save never
    /// writes over it, and what could be read takes its place with the kept file's name in it. When that place can't be written, as on a full disk, what
    /// could be read is given all the same, and the next start reads it from the kept file again.
    /// </summary>
    /// <param name="path">The phone's file.</param>
    /// <param name="clock">Dates the kept file's name.</param>
    /// <param name="write">Writes a file; a test passes one that fails as a full disk does.</param>
    internal static PhoneData Load(string path, TimeProvider clock, Action<string, byte[]>? write = null)
    {
        if (!File.Exists(path))
        {
            // why: a kept file and no file in its place means that the place was never written
            return Kept(path) is { } kept ? Replace(path, kept, ReadPhone(File.ReadAllBytes(kept)).Data, write) : PhoneData.New;
        }

        var (read, whole) = ReadPhone(File.ReadAllBytes(path));
        if (read is not null && whole)
        {
            return read;
        }

        var aside = Aside(path, clock);
        File.Move(path, aside);
        return Replace(path, aside, read, write);
    }

    internal static byte[] Write(StoredLink link) => link.IsUnreadable
        ? throw new ArgumentException("what couldn't be read is never written over", nameof(link))
        : AwJson.Serialize(new LinkRecord(link.Pin?.Type, link.Pin?.Sha256, link.Credential?.Value, link.Paired?.Install.Value, link.Paired?.Device.Value, Version), _json);

    internal static StoredLink ReadLink(ReadOnlySpan<byte> bytes) => AwJson.Deserialize<LinkRecord>(bytes, _json).Match(static r => Link(r), static _ => StoredLink.Unreadable);

    private static (PhoneData? Data, bool Whole) Read(PhoneRecord r)
    {
        SavedComputer[] computers = [.. r.Computers.Select(static c => Saved(c)).OfType<SavedComputer>()];
        var data = new PhoneData(computers, r.LockOn, TimeSpan.FromSeconds(Math.Max(0, r.LockAfterSeconds))) { SetAside = r.SetAside, Removed = r.Removed ?? [] };
        return (data, computers.Length == r.Computers.Count);
    }

    // Writes beside the file and renames, so half a file never stands in its place.
    private static PhoneData Replace(string path, string aside, PhoneData? read, Action<string, byte[]>? write)
    {
        var data = (read ?? PhoneData.New) with { SetAside = Path.GetFileName(aside) };
        var next = path + ".next";
        try
        {
            (write ?? File.WriteAllBytes)(next, Write(data));
            File.Move(next, path, overwrite: true);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: the app must start. The kept file still holds everything, and half a copy only takes room
            Drop(next);
        }

        return data;
    }

    private static void Drop(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            // why: it stays; the next repair of a damaged file at a start writes over it
        }
    }

    // The file that was kept aside last, or null. A rename keeps the time the file was written.
    private static string? Kept(string path)
    {
        var folder = Path.GetDirectoryName(path) ?? string.Empty;
        return Directory.Exists(folder)
            ? Directory.GetFiles(folder, $"{Path.GetFileNameWithoutExtension(path)}.unreadable-*{Path.GetExtension(path)}").MaxBy(File.GetLastWriteTimeUtc)
            : null;
    }

    private static string Aside(string path, TimeProvider clock)
    {
        var stem = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileNameWithoutExtension(path)}.unreadable-{clock.GetUtcNow():yyyyMMdd-HHmmss}"));
        var aside = stem + Path.GetExtension(path);
        for (var n = 2; File.Exists(aside); n++)
        {
            aside = string.Create(CultureInfo.InvariantCulture, $"{stem}-{n}{Path.GetExtension(path)}");
        }

        return aside;
    }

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
        saved.PinnedHost,
        saved.StartPrompt,
        saved.StartSent,
        saved.WantsNotices,
        saved.MayHoldAddress,
        saved.AddressConfirmed,
        saved.LacksAppleKey);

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
                StartPrompt = record.StartPrompt,
                StartSent = record.StartSent,
                WantsNotices = record.WantsNotices,
                MayHoldAddress = record.MayHoldAddress,
                AddressConfirmed = record.AddressConfirmed,
                LacksAppleKey = record.LacksAppleKey,
            }, static _ => null);

    // Half of a pin or of a pairing is damage, as a newer format is: dropping the half would read as a computer this phone never trusted.
    private static StoredLink Link(LinkRecord record)
    {
        var paired = record.Device is { } device && InstallId.Create(record.Install) is { IsSuccess: true } install ? new PairedInstall(install.Value, new DeviceId(device)) : null;
        var damaged = record.Version > Version
            || (record.PinType is null) != (record.PinSha256 is null)
            || (paired is null && (record.Device is not null || record.Install is not null));
        return damaged
            ? StoredLink.Unreadable
            : new(
                record is { PinType: { } type, PinSha256: { } sha256 } ? new HostKeyPin(type, sha256) : null,
                record.Credential is { } credential ? new DeviceCredential(credential) : null,
                paired);
    }
}
