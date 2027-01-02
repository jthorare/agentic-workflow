using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.iOS.Host.Fixtures;

/// <summary>Files with made-up data in a folder that goes again, so nothing is encrypted and no backup is told.</summary>
internal sealed class PlainFiles(string folder) : IProtectedFiles
{
    /// <inheritdoc />
    public string Folder { get; } = folder;

    /// <inheritdoc />
    public void WriteEncrypted(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    /// <inheritdoc />
    public void KeepOutOfBackups(string path)
    {
    }
}
