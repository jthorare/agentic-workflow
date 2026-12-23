namespace Aw.Sindri.Ui.Phone.Tests.Support;

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("aw-phone-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
