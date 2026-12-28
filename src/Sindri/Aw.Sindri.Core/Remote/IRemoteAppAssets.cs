namespace Aw.Sindri.Core.Remote;

/// <summary>The files of the page the remote port serves under /app (boards PR 13). They are public: anyone who reaches the port reads them before pairing, so none holds a secret.</summary>
public interface IRemoteAppAssets
{
    /// <summary>Finds one file.</summary>
    /// <param name="path">The path under /app, without a leading slash; empty for the page itself.</param>
    /// <returns>The file, or null when there is none by that name.</returns>
    public RemoteAppAsset? Find(string path);
}
