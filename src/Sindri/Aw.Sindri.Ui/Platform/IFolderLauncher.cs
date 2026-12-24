namespace Aw.Sindri.Ui.Platform;

/// <summary>Optional platform support for opening local folders without handing paths to an editor.</summary>
internal interface IFolderLauncher
{
    /// <summary>Opens a local directory only. Returns false if invalid, missing or refused.</summary>
    /// <param name="path">The session's working directory.</param>
    /// <returns>Whether the system accepted the directory.</returns>
    public Task<bool> OpenFolder(string path);
}
