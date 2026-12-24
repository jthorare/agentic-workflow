namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>A login banner for a scratch sshd, in a temp folder of its own.</summary>
internal sealed class BannerFile : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("aw-banner-");

    internal BannerFile(string line)
    {
        File.WriteAllText(Path, line + "\n");
    }

    internal string Path => System.IO.Path.Combine(_root.FullName, "banner");

    public void Dispose() => _root.Delete(recursive: true);
}
