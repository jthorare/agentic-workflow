namespace Aw.Sindri.Ui.Platform;

/// <summary>Optional platform support for showing a file in the system's file browser without opening it.</summary>
internal interface IFileRevealer
{
    /// <summary>Selects the file in Finder; elsewhere opens its folder. The file itself is never opened or run.</summary>
    /// <param name="path">The file's absolute path.</param>
    /// <returns>Whether the system took it.</returns>
    public Task<bool> Reveal(string path);
}
