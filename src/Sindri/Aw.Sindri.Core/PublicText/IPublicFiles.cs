using Aw.Kernel;

namespace Aw.Sindri.Core.PublicText;

/// <summary>The files a check is pointed at (port).</summary>
public interface IPublicFiles
{
    /// <summary>Reads a file, or every file under a folder.</summary>
    /// <param name="path">The file or folder.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Each file's text by its name ('/' between folders), or SND-PUBLIC-001 when one is missing or is no text.</returns>
    public ValueTask<Result<IReadOnlyDictionary<string, string>>> Read(string path, CancellationToken cancellationToken);

    /// <summary>Writes a folder's files. The folder is empty or missing, and in no git repo: nothing enters a clone before it was checked.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="files">Each file's text by its name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or SND-PUBLIC-001 saying why nothing was written.</returns>
    public ValueTask<Result<Unit>> Write(string folder, IReadOnlyDictionary<string, string> files, CancellationToken cancellationToken);
}
