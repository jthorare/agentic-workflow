using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;
using Foundation;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>The computers in one file in the app's own folder. It holds names, hosts and users, no secret. It stays out of backups: the keys it needs don't move to another phone.</summary>
internal sealed class PhoneFile : IPhoneStore
{
    private static readonly string _path = Path.Combine(
        NSSearchPath.GetDirectories(NSSearchPathDirectory.ApplicationSupportDirectory, NSSearchPathDomain.User)[0], "computers.json");

    /// <inheritdoc />
    public PhoneData Load() => File.Exists(_path) ? PhoneStorage.ReadPhone(File.ReadAllBytes(_path)) : PhoneData.New;

    /// <inheritdoc />
    public void Save(PhoneData data)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(_path) ?? throw new InvalidOperationException("the file has a folder"));
        using var bytes = NSData.FromArray(PhoneStorage.Write(data));
        var saved = bytes.Save(_path, NSDataWritingOptions.Atomic | NSDataWritingOptions.FileProtectionCompleteUntilFirstUserAuthentication, out var error);
        using var reason = error;
        if (!saved)
        {
            throw new IOException($"the computers weren't saved: {error?.LocalizedDescription}");
        }

        using var file = NSUrl.FromFilename(_path);
        _ = file.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(value: true));
    }
}
