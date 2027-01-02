using Aw.Kernel;

namespace Aw.Hooks.Core.Ports;

/// <summary>Reads and replaces a person's own agent configuration file without losing its link, mode or content.</summary>
public interface IProviderConfigFiles
{
    /// <summary>Reads the file.</summary>
    /// <param name="path">The configuration file; a symlink is followed.</param>
    /// <returns>The text, null when the file isn't there, or AW-HOOK-010 when it can't be read or its link is broken.</returns>
    public Result<string?> Read(string path);

    /// <summary>Replaces the file in one step. A symlink stays a symlink, an existing mode stays, and a new file is 0600.</summary>
    /// <param name="path">The configuration file.</param>
    /// <param name="text">The whole new text.</param>
    /// <returns>The path written, or AW-HOOK-010 when the file or its folder can't be written.</returns>
    public Result<string> Write(string path, string text);

    /// <summary>Copies the file to a new name beside it, readable by its owner only.</summary>
    /// <param name="path">The configuration file.</param>
    /// <returns>The copy's path, or AW-HOOK-010.</returns>
    public Result<string> Backup(string path);

    /// <summary>Whether the path is a file this user can run.</summary>
    /// <param name="path">The program's path.</param>
    /// <returns>True when it can run.</returns>
    public bool IsExecutable(string path);
}
