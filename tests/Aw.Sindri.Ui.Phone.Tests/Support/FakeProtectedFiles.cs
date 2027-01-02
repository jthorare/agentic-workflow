using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Protected files in a folder of the test. It notes what was asked of the phone for each file, and can refuse as a locked phone does.</summary>
internal sealed class FakeProtectedFiles(string folder) : IProtectedFiles
{
    public string Folder { get; } = folder;

    /// <summary>Gets the files that were written encrypted.</summary>
    internal CallLog Encrypted { get; } = [];

    /// <summary>Gets what was kept out of backups, after its last write.</summary>
    internal HashSet<string> OutOfBackups { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether the phone is locked, so that nothing can be written.</summary>
    internal bool IsLocked { get; set; }

    /// <summary>Gets or sets what runs before a write reaches the disk.</summary>
    internal Action? Writing { get; set; }

    /// <summary>Gets the files there are.</summary>
    internal string[] Files => Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*", SearchOption.AllDirectories) : [];

    public void WriteEncrypted(string path, byte[] bytes)
    {
        Writing?.Invoke();
        if (IsLocked)
        {
            throw new IOException("the phone is locked");
        }

        File.WriteAllBytes(path, bytes);
        Encrypted.Add(path);

        // why: on iOS a replaced file is a new one, without the old one's flag
        lock (OutOfBackups)
        {
            _ = OutOfBackups.Remove(path);
        }
    }

    public void KeepOutOfBackups(string path)
    {
        Assert.True(Path.Exists(path), $"{path} isn't there yet");
        lock (OutOfBackups)
        {
            _ = OutOfBackups.Add(path);
        }
    }
}
