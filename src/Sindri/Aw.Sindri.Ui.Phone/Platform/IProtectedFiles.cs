namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Port: files that the phone itself encrypts and that never leave it. Everything else about them is plain file work in the app.</summary>
public interface IProtectedFiles
{
    /// <summary>Gets the folder they are in. It need not exist yet.</summary>
    public string Folder { get; }

    /// <summary>
    /// Replaces a file in one step. It is encrypted so that it can be read only while the phone is unlocked (NSFileProtectionComplete on iOS), from its first byte on.
    /// An <see cref="IOException"/> says that it couldn't be written, as when the phone is locked.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="bytes">Its new content.</param>
    public void WriteEncrypted(string path, byte[] bytes);

    /// <summary>Keeps a file or a folder out of every backup (NSURLIsExcludedFromBackupKey on iOS). An <see cref="IOException"/> says that it couldn't.</summary>
    /// <param name="path">The file or the folder. It exists.</param>
    public void KeepOutOfBackups(string path);
}
