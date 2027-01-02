using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Adapters;

/// <summary>Files in the app's own folder that iOS encrypts with a key it holds only while the phone is unlocked.</summary>
internal sealed class ProtectedFiles : IProtectedFiles
{
    /// <inheritdoc />
    public string Folder { get; } = Path.Combine(
        NSSearchPath.GetDirectories(NSSearchPathDirectory.ApplicationSupportDirectory, NSSearchPathDomain.User)[0], "snapshots");

    /// <inheritdoc />
    public void WriteEncrypted(string path, byte[] bytes)
    {
        using var data = NSData.FromArray(bytes);

        // FileProtectionComplete is NSFileProtectionComplete, given with the write so that no readable copy is there first.
        var saved = data.Save(path, NSDataWritingOptions.Atomic | NSDataWritingOptions.FileProtectionComplete, out var error);
        using var reason = error;
        if (!saved)
        {
            throw new IOException($"the snapshot wasn't saved: {error?.LocalizedDescription}");
        }
    }

    /// <inheritdoc />
    public void KeepOutOfBackups(string path)
    {
        using var url = NSUrl.FromFilename(path);
        var kept = url.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(value: true), out var error);
        using var reason = error;
        if (!kept)
        {
            throw new IOException($"the snapshot wasn't kept out of backups: {error?.LocalizedDescription}");
        }
    }
}
