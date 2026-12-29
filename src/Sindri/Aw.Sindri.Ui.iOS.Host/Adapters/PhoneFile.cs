using Aw.Sindri.Ui.Phone.Platform;
using Aw.Sindri.Ui.Phone.Storage;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>The computers in one file in the app's own folder. It holds names, hosts and users, no secret. It stays out of backups: the keys it needs don't move to another phone.</summary>
internal sealed class PhoneFile : IPhoneStore
{
    private static readonly string _path = Path.Combine(
        NSSearchPath.GetDirectories(NSSearchPathDirectory.ApplicationSupportDirectory, NSSearchPathDomain.User)[0], "computers.json");

    /// <inheritdoc />
    public string? ChatFolder
    {
        get
        {
            var folder = Path.Combine(Path.GetDirectoryName(_path) ?? string.Empty, "chats");
            try
            {
                _ = Directory.CreateDirectory(folder);
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
            {
                // why: a full or broken disk must not stop connecting or removing a computer; the typed text is then only not kept
                return null;
            }

            using var url = NSUrl.FromFilename(folder);
            _ = url.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(value: true));
            return folder;
        }
    }

    /// <inheritdoc />
    public void ForgetChats(string computer) => ChatFile.Forget(ChatFolder, computer);

    /// <inheritdoc />
    public void ForgetCards(string computer) => ChatFile.ForgetCards(ChatFolder, computer);

    /// <inheritdoc />
    public PhoneData Load()
    {
        var data = PhoneStorage.Load(_path, TimeProvider.System);
        LeaveOutOfBackups(_path);   // why: a file that was read in part is written again, and that write carries no such mark
        LeaveOutOfBackups(_path + ".next");   // why: half a copy that couldn't be deleted can hold host names
        return data;
    }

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

        LeaveOutOfBackups(_path);
    }

    // Without a file there is nothing to mark, and iOS says so by returning false.
    private static void LeaveOutOfBackups(string path)
    {
        using var file = NSUrl.FromFilename(path);
        _ = file.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(value: true));
    }
}
